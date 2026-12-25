using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using Newtonsoft.Json.Linq;

namespace GenerationGame.WorldLife
{
    /// <summary>
    /// What happened in a world, a day to a file (Docs/WorldSave_Plan_20261211.md 4, 14: the town log is all kept): log/day-NNN.jsonl.gz,
    /// compressed (the harbour's day is 700 KB as text, 70 KB so), one line for each thing that happened, in order (where someone set off for, came to, began doing, who met whom, every talk with
    /// its words), and the day's end last (purses, larders, who sold what). A world's state keeps only its last days of this (what the
    /// world looks back at); the days before are here, and read back in front of them (Into) the town log is the one kept all along.
    /// </summary>
    public static class LifeJournal
    {
        public const string FolderName = "log";

        static readonly JsonSerializerSettings Settings = new JsonSerializerSettings
        {
            Formatting = Formatting.None,
            NullValueHandling = NullValueHandling.Ignore,
            // What is as a new one has it (no one else, no seconds) is left out, and read back as that.
            DefaultValueHandling = DefaultValueHandling.Ignore,
            Converters = { new StringEnumConverter() },
        };

        /// <summary>The files of the days after this one (of years taken back).</summary>
        public static List<string> After(string folder, int day) => !Directory.Exists(folder) ? new List<string>() : Directory.GetFiles(folder, "day-*.jsonl.gz")
            .Where(f => int.TryParse(Path.GetFileName(f).Substring(4).Split('.')[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) && n - 1 > day).ToList();

        public static string FileOf(string folder, int day) => Path.Combine(folder, "day-" + (day + 1).ToString("000", CultureInfo.InvariantCulture) + ".jsonl.gz");

        /// <summary>A day of the world's as its file holds it: what happened (from memory), and its end when it has ended.</summary>
        public static string Text(LifeWorld world, int day)
        {
            var text = new StringBuilder();
            foreach (var e in world.Events.Where(e => LifeWorld.DayOf(e.Time) == day))
                text.Append(JsonConvert.SerializeObject(e, Settings)).Append('\n');
            if (world.DayEnd(day) is LifeDayEnd end)
                text.Append(JsonConvert.SerializeObject(new { End = end, Day = day }, Settings)).Append('\n');
            return text.ToString();
        }

        /// <summary>
        /// The days of a world to write now (on its thread; Write them anywhere): each day it has whole in memory not yet in `folder`,
        /// and its last two again (they may still grow). Written again, a day is the same file: nothing is ever there twice.
        /// </summary>
        public static List<(int Day, string Text)> Due(LifeWorld world, string folder)
        {
            var due = new List<(int, string)>();
            if (world.Events.Count == 0)
                return due;
            int first = LifeWorld.DayOf(world.Events[0].Time), last = LifeWorld.DayOf(world.Now);
            // The first day in memory is whole only when it began there (a world read back keeps whole days).
            for (int day = first; day <= last; ++day)
                if (day >= last - 1 || !File.Exists(FileOf(folder, day)))
                    due.Add((day, Text(world, day)));
            return due;
        }

        /// <summary>Writes days (Due's) to the folder: each file whole or not at all.</summary>
        public static void Write(string folder, IEnumerable<(int Day, string Text)> days)
        {
            Directory.CreateDirectory(folder);
            foreach (var (day, text) in days)
            {
                if (text.Length == 0)
                    continue;
                string file = FileOf(folder, day), part = file + ".part";
                using (var stream = File.Create(part))
                using (var zip = new System.IO.Compression.GZipStream(stream, System.IO.Compression.CompressionLevel.Optimal))
                {
                    var bytes = new UTF8Encoding(false).GetBytes(text);
                    zip.Write(bytes, 0, bytes.Length);
                }
                if (File.Exists(file))
                    File.Delete(file);
                File.Move(part, file);
            }
        }

        /// <summary>A day's file read back: what happened, and the day's end (null before it ended); none when there is no file.</summary>
        public static (List<LifeEvent> Events, LifeDayEnd End) Read(string folder, int day)
        {
            var events = new List<LifeEvent>();
            LifeDayEnd end = null;
            string file = FileOf(folder, day);
            if (!File.Exists(file))
                return (events, null);
            var serializer = JsonSerializer.Create(Settings);
            using (var stream = File.OpenRead(file))
            using (var zip = new System.IO.Compression.GZipStream(stream, System.IO.Compression.CompressionMode.Decompress))
            using (var reader = new StreamReader(zip, Encoding.UTF8))
            for (string line = reader.ReadLine(); line != null; line = reader.ReadLine())
            {
                if (line.Length == 0)
                    continue;
                var o = JObject.Parse(line);
                if (o["End"] is JObject e)
                    end = e.ToObject<LifeDayEnd>(serializer);
                else
                    events.Add(o.ToObject<LifeEvent>(serializer));
            }
            return (events, end);
        }

        /// <summary>The days written in a folder (0 the first).</summary>
        public static List<int> Days(string folder) => !Directory.Exists(folder) ? new List<int>()
            : Directory.GetFiles(folder, "day-*.jsonl.gz").Select(f => int.TryParse(Path.GetFileName(f).Substring(4, 3), NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) ? n - 1 : -1)
                .Where(d => d >= 0).OrderBy(d => d).ToList();

        /// <summary>
        /// The days written before what the world has in memory, put in front of it (what happened, the talks, the days' ends): for its
        /// town log of days gone (LifeLog.Write), and nothing else (the world looks back three days at most; these are older).
        /// </summary>
        public static int Into(LifeWorld world, string folder)
        {
            int before = world.Events.Count == 0 ? LifeWorld.DayOf(world.Now) : LifeWorld.DayOf(world.Events[0].Time);
            var events = new List<LifeEvent>();
            var ends = new List<(int, LifeDayEnd)>();
            foreach (int day in Days(folder).Where(d => d < before))
            {
                var (those, end) = Read(folder, day);
                events.AddRange(those);
                if (end != null)
                    ends.Add((day, end));
            }
            world.TakeHistory(events, ends);
            return events.Count;
        }
    }

    public sealed partial class LifeWorld
    {
        /// <summary>What happened before what the world has in memory (LifeJournal.Into): in front of its own, for its log.</summary>
        internal void TakeHistory(List<LifeEvent> events, List<(int Day, LifeDayEnd End)> ends)
        {
            Events.InsertRange(0, events);
            // The state keeps more days of talks than of what happened: only those before the talks it has.
            double talksFrom = Talks.Count > 0 ? Talks[0].Time : double.PositiveInfinity;
            Talks.InsertRange(0, events.Where(e => e.Kind == LifeEvent.Kinds.Talk && e.Talk != null && e.Talk.Time < talksFrom).Select(e => e.Talk));
            foreach (var (day, end) in ends)
                if (!_days.ContainsKey(day))
                    _days[day] = end;
        }
    }
}
