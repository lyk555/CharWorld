using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using GenerationGame.Text;

namespace GenerationGame.WorldLife
{
    /// <summary>
    /// Someone (or a kind of people) whose look is still to be made: the words the life code gives for it, and the folder in the life
    /// folder their character code goes into. A kind is made once for all of them (Count: how many the town has, the highest variant).
    /// Again: their code was made from other words, and these are the new ones (a change to the same person).
    /// </summary>
    public sealed class LifeMakeJob
    {
        public string Id = "", Name = "", Who = "", Folder = "";
        /// <summary>Where and when the town is (life.town{ about }), said with the words; a change to it alone makes no one again.</summary>
        public string About = "";
        public bool Kind, Again;
        /// <summary>What is to be different about someone already made, in the god's words (LifeMaking.AskedFile); "" for nothing.</summary>
        public string Change = "";
        public int Count = 1;
        /// <summary>An animal: its species, how it is built, how big ("" a person).</summary>
        public string Animal = "";

        /// <summary>Whether the two are for the same words (one being made is let go on when it is still wanted).</summary>
        public bool Same(LifeMakeJob other) => other != null && Folder == other.Folder && Who == other.Who && Change == other.Change;
    }

    /// <summary>
    /// Which people the character agent still has to make for a town (Docs/LivingWorld_Plan_20261128.md 5): each person written with
    /// words of their own (who) and each kind someone is one of, whose folder has no character code yet, or whose code was made from
    /// other words. What is made goes into their folder with the words it was made from (who.txt), so a town saved again with the same
    /// words asks for nothing. People whose code was given outright (placed, hand-written) are never made.
    /// </summary>
    public static class LifeMaking
    {
        /// <summary>A person is a folder of Lua that begins at CodeFile (Docs/LowPolyCharacter_Plan_20261218.md 6).</summary>
        public const string CodeFile = "build.lua", WhoFile = "who.txt";

        /// <summary>
        /// In someone's folder while a change to how they look (the god's: "put her in a blue coat") is still to be made: its words. What
        /// they were made from (who.txt) stays as it is: the change is on top of it.
        /// </summary>
        public const string AskedFile = "asked.txt";

        /// <summary>The protagonist's folder in a life folder (and their id in a job).</summary>
        public const string Player = LifeWorld.PlayerId;

        /// <summary>Whether people's looks are made by a character agent (the game). The character world draws them from what they wear (LifePerson.Dress): nothing to make.</summary>
        public static bool Modelled = true;

        /// <param name="others">Animals in the world that are not in the town's code (the god's, those born here).</param>
        public static List<LifeMakeJob> Jobs(LifeTown town, string lifeFolder, IEnumerable<LifeAnimal> others = null)
        {
            var jobs = new List<LifeMakeJob>();
            if (!Modelled)
                return jobs;
            foreach (var kind in town.Kinds)
            {
                var of = town.People.Where(p => p.Kind == kind.Id && p.Code == kind.Code).ToList();
                if (of.Count == 0)
                    continue;
                Add(jobs, lifeFolder, new LifeMakeJob
                {
                    Id = kind.Id, Name = kind.Name, Who = kind.Who, Folder = kind.Code, Kind = true, Count = of.Max(p => p.Variant), About = town.About,
                });
            }
            foreach (var person in town.People.Where(p => p.Who.Length > 0 && p.Kind.Length == 0 && p.Code == LifeCode.PeopleFolder + "/" + p.Id))
                Add(jobs, lifeFolder, new LifeMakeJob { Id = person.Id, Name = person.Name, Who = person.Who, Folder = person.Code, About = town.About });
            // Animals: a species once for all of them here, one with a look of its own by itself.
            foreach (var look in town.Animals.Concat(others ?? Enumerable.Empty<LifeAnimal>()).GroupBy(a => a.Code))
            {
                var one = look.First();
                var species = town.SpeciesAs(one.Species);
                if (species == null || look.Key.Length == 0)
                    continue;
                bool own = one.Who.Length > 0;
                Add(jobs, lifeFolder, new LifeMakeJob
                {
                    Id = own ? one.Id : one.Species, Name = own && one.Name.Length > 0 ? one.Name : species.Name, Who = own ? one.Who : species.Who.Length > 0 ? species.Who : species.Name, Folder = look.Key, Kind = !own,
                    Count = own ? 1 : look.Count(), About = town.About, Animal = $"{species.Id} ({species.Name}), character.plan '{species.Plan}', about {species.Height.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)} m high"
                        + (species.Plan == "quadruped" ? " at the shoulder" : species.Plan == "fish" ? " (its depth)" : " standing"),
                });
            }
            // Changes asked for to people already made, and the protagonist.
            foreach (string id in town.People.Where(p => p.Code == LifeCode.PeopleFolder + "/" + p.Id).Select(p => p.Id).Union(town.Looks.Keys))
                if (jobs.All(j => j.Folder != LifeCode.PeopleFolder + "/" + id) && Asked(lifeFolder, LifeCode.PeopleFolder + "/" + id) is string change)
                    jobs.Add(new LifeMakeJob
                    {
                        Id = id, Name = town.Person(id)?.Name ?? "", Who = town.Person(id)?.Who ?? "", Folder = LifeCode.PeopleFolder + "/" + id, About = town.About, Change = change,
                    });
            if (Asked(lifeFolder, Player) is string walker)
                jobs.Add(File.Exists(Path.Combine(lifeFolder, Player, CodeFile))
                    ? new LifeMakeJob { Id = Player, Name = Tongue.S("主角"), Folder = Player, About = town.About, Change = walker }
                    : new LifeMakeJob { Id = Player, Name = Tongue.S("主角"), Folder = Player, About = town.About, Who = walker });
            return jobs;
        }

        static string Asked(string lifeFolder, string folder)
        {
            string file = Path.Combine(lifeFolder, folder, AskedFile);
            string words = File.Exists(file) ? File.ReadAllText(file, Encoding.UTF8).Trim() : "";
            return words.Length > 0 ? words : null;
        }

        /// <summary>
        /// A change to how someone looks (or, for the protagonist not made yet, how they look) asked for: Jobs has it from now. One asked
        /// for before and not made yet stays, with this after it.
        /// </summary>
        public static void Ask(string lifeFolder, string folder, string words)
        {
            string before = Asked(lifeFolder, folder);
            Directory.CreateDirectory(Path.Combine(lifeFolder, folder));
            File.WriteAllText(Path.Combine(lifeFolder, folder, AskedFile), before == null ? words.Trim() : before + "\n" + words.Trim(), new UTF8Encoding(false));
        }

        static void Add(List<LifeMakeJob> jobs, string lifeFolder, LifeMakeJob job)
        {
            string folder = Path.Combine(lifeFolder, job.Folder);
            string code = Path.Combine(folder, CodeFile), who = Path.Combine(folder, WhoFile);
            if (!File.Exists(code))
            {
                jobs.Add(job);
                return;
            }
            string was = File.Exists(who) ? File.ReadAllText(who, Encoding.UTF8).Trim() : null;
            if (was != null && was != job.Who.Trim())
            {
                job.Again = true;
                jobs.Add(job);
            }
        }

        /// <summary>Whether their character code is there (they can be shown).</summary>
        public static bool Made(LifePerson person, string lifeFolder) => !Modelled || File.Exists(Path.Combine(lifeFolder, person.Code, CodeFile));

        /// <summary>
        /// The request for the character agent, as the town's code says it: the words as they are; for a kind, with how many there are
        /// and that one code makes each of them; for a change, that it is a change; and where and when the town is, when its code says.
        /// </summary>
        public static string Request(LifeMakeJob job)
        {
            string where = job.About.Length > 0 ? $"\n\n(Where and when they live: {job.About})" : "";
            if (job.Change.Length > 0)
                return "A change to this person, who is already made. Everything not named here stays as it is: " + job.Change + where;
            if (job.Again)
                return (job.Kind ? $"Now this kind of people is: {job.Who} ({job.Count} of them in the town; one code for all of them, each by character.variant())." : $"Now this person is: {job.Who}") + where;
            if (job.Animal.Length > 0)
                return $"An animal, not a person: {job.Who}\n\n(A {job.Animal}." + (job.Kind ? $" {job.Count} of them live in the town: one code makes each of them by character.variant(), 1 to {Math.Max(6, job.Count)}, each a little different (colour, build, size)." : "") + ")";
            if (!job.Kind)
                return job.Who + where;
            return $"{job.Who}\n\n(A kind of people: {job.Count} of them live in the town. Make one character code that makes each of them by character.variant(), 1 to {job.Count}, so that they read as one kind and each can be told from the others.)" + where;
        }

        /// <summary>Keeps what was made: their files, in the place of those that were there, and the words they were made from.</summary>
        public static void Done(string lifeFolder, LifeMakeJob job, IReadOnlyDictionary<string, string> files)
        {
            if (files == null || !files.TryGetValue(CodeFile, out string code) || string.IsNullOrWhiteSpace(code))
                throw new ArgumentException("no character code was made for " + job.Id);
            string folder = Path.Combine(lifeFolder, job.Folder);
            Directory.CreateDirectory(folder);
            var utf8 = new UTF8Encoding(false);
            foreach (string old in Directory.GetFiles(folder, "*.lua"))
                File.Delete(old);
            foreach (var file in files)
                File.WriteAllText(Path.Combine(folder, Path.GetFileName(file.Key)), file.Value, utf8);
            string asked = Path.Combine(folder, AskedFile);
            if (job.Change.Length == 0)
                File.WriteAllText(Path.Combine(folder, WhoFile), job.Who.Trim(), utf8);
            // Done as asked; more asked for meanwhile is still to be made.
            string now = Asked(lifeFolder, job.Folder), was = job.Folder == Player && job.Change.Length == 0 ? job.Who : job.Change;
            if (now != null && now == was)
                File.Delete(asked);
            else if (now != null && was.Length > 0 && now.StartsWith(was + "\n", StringComparison.Ordinal))
                File.WriteAllText(asked, now.Substring(was.Length + 1), utf8);
        }
    }
}
