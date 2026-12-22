using Slipline.Core;

namespace Slipline
{
    public enum LevelId { Countryside = 0, City = 1, Downhill = 2, CarPark = 3 }

    /// <summary>
    /// The levels: each has its own road character (<see cref="CourseStyle"/>), scenery and light, its own
    /// fixed start-to-finish course and its own records.
    /// </summary>
    public static class Levels
    {
        public class Info
        {
            public LevelId id;
            public string name, tagline;
            public CourseStyle style;
            public int sprintSeed;
        }

        public static readonly Info[] All =
        {
            new Info { id = LevelId.Countryside, name = "Countryside", tagline = "Sweeping corners through the pines", style = CourseStyle.Country, sprintSeed = 20261222 },
            new Info { id = LevelId.City, name = "City", tagline = "Right-angle corners between the blocks", style = CourseStyle.City, sprintSeed = 20261223 },
            new Info { id = LevelId.Downhill, name = "Downhill", tagline = "A mountain pass full of hairpins", style = CourseStyle.Downhill, sprintSeed = 20261224 },
            new Info { id = LevelId.CarPark, name = "Car Park", tagline = "Tight turns between concrete pillars", style = CourseStyle.CarPark, sprintSeed = 20261225 },
        };

        public static Info Get(LevelId id) => All[(int)id];
        public static Info Get(int i) => All[i < 0 || i >= All.Length ? 0 : i];
    }
}
