using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using GenerationGame.WorldLife;

namespace GenerationGame.LifeAgent
{
    /// <summary>A named thing of the scene and the box it fills (the scene's metres and axes, Blender's: Z up).</summary>
    public sealed class LifeThing
    {
        public string Name = "";
        public double[] Min = new double[3], Max = new double[3];
    }

    /// <summary>Ground one stands on: its height and the named thing it is the top of ("" when it is the bare ground).</summary>
    public sealed class LifeGround
    {
        public double Height;
        public string Thing = "";
    }

    /// <summary>A mark drawn on the map: a place (large, numbered), a spot (small), a person (a dot of their own colour).</summary>
    public sealed class LifeMark
    {
        public enum Kinds { Place, Spot, Person }
        public Kinds Kind;
        public double[] At = new double[3];
        /// <summary>The number written by it (the result's legend says whose it is).</summary>
        public int Number;
    }

    /// <summary>What the map is to show: the ground seen from above around a point, with marks on it.</summary>
    public sealed class LifeMapRequest
    {
        /// <summary>The middle of the map (x, y) and how many metres it is across.</summary>
        public double[] Centre = new double[2];
        public double Size = 120;
        public int MaxSize = 1024;
        public List<LifeMark> Marks = new List<LifeMark>();
    }

    public sealed class LifeImage
    {
        public byte[] Bytes = new byte[0];
        public string MediaType = "image/jpeg";
        public int Width, Height;
        /// <summary>What of the request the host could not do as asked, in words for the model.</summary>
        public string Note;
    }

    /// <summary>
    /// A scene whose own metres go another way than the ledger's: points are told to the agent, and taken from it, in the scene's own
    /// (x, z, and the height y last), so what it reads in the scene's code is what it writes.
    /// </summary>
    public interface ILifeFrame
    {
        double[] Tell(double[] ledger);
        double[] Hear(double x, double z, double y);
        double TellFace(double face);
        /// <summary>What the numbers of a point are, for the map's result.</summary>
        string Axes { get; }
    }

    /// <summary>
    /// The scene the residents' agent writes a town for, as the host has it (the agent only reads it: Docs/LivingWorld_Plan_20261128.md 8):
    /// its named things, its own code (the scene agent's project files: where the houses and streets are), where one can stand, a map
    /// from above, and the ways people walk (for the town's log). Called from worker threads.
    /// </summary>
    public interface ILifeScene
    {
        /// <summary>Every named thing of the scene with its box.</summary>
        IReadOnlyList<LifeThing> Things();

        /// <summary>The scene's own code files (paths in its project folder), and one's text (null when there is none).</summary>
        IReadOnlyList<string> CodeFiles();
        string ReadCode(string path);

        /// <summary>
        /// What is underfoot at (x, y) coming down from a little above z (from the top of everything when z is far up): its height and
        /// the thing it is (a street, a roof, the sea); null when there is nothing.
        /// </summary>
        Task<LifeGround> GroundAsync(double x, double y, double z, CancellationToken cancellation);

        /// <summary>The ground from above with the marks on it.</summary>
        Task<LifeImage> MapAsync(LifeMapRequest request, CancellationToken cancellation);

        /// <summary>How far people walk between two points (the walking mesh when there is one); null: the straight line, a little longer.</summary>
        ILifeRoutes Routes { get; }
    }
}
