namespace Slipline
{
    /// <summary>A map to drive on.</summary>
    public sealed class Map
    {
        /// <summary>Its number in the saved records. 0 to 3 were the generated roads the game had before.</summary>
        public readonly int id;
        public readonly string name;
        /// <summary>
        /// Nothing but flat ground: there is no road to follow and nothing to crash into, so a run lasts until the player leaves,
        /// and has neither modes nor records.
        /// </summary>
        public readonly bool plain;

        Map(int id, string name, bool plain) { this.id = id; this.name = name; this.plain = plain; }

        /// <summary>A town rebuilt from open map data by tools/build-town. The menu shows it, too.</summary>
        public static readonly Map Town = new Map(4, "Sulzbach", false);
        /// <summary>A plain, flat surface for trying things out (<see cref="FlatGround"/>).</summary>
        public static readonly Map Test = new Map(5, "Test", true);
        public static readonly Map[] All = { Town, Test };
    }
}
