using Slipline.Core;
using UnityEngine;

namespace Slipline
{
    /// <summary>One paint option: base colour plus metallic and smoothness for the clear-coated body.</summary>
    [System.Serializable]
    public struct CarPaint
    {
        public string name;
        public Color color;
        [Range(0f, 1f)] public float metallic;
        [Range(0f, 1f)] public float smoothness;

        public CarPaint(string name, Color color, float metallic, float smoothness)
        {
            this.name = name; this.color = color; this.metallic = metallic; this.smoothness = smoothness;
        }
    }

    /// <summary>
    /// A car in the garage: its name, handling and paints, plus the model to load
    /// (Resources/Slipline/Cars/&lt;id&gt;.glb, from the web game's parametric models or tools/build-car).
    /// </summary>
    [System.Serializable]
    public class CarEntry
    {
        public string id, displayName, category, tagline, drivetrain;
        public int unlockScore;
        public float wheelRadius, length, width, height;
        public Color caliper;
        /// <summary>End of the right-hand exhaust pipes in the car's frame (m); mirrored for the left. Zero: no flames.</summary>
        public Vector3 exhaust;
        public VehicleParams physics;
        public CarPaint[] paints;

        public string ModelPath => CarCatalog.ModelFolder + id;
    }

    /// <summary>All cars. The data lives in CarCatalog.Generated.cs (npm run export-cars).</summary>
    public static partial class CarCatalog
    {
        public const string ModelFolder = "Slipline/Cars/";

        public static CarEntry Get(int index) => All[((index % All.Length) + All.Length) % All.Length];

        public static int IndexOf(string id)
        {
            for (int i = 0; i < All.Length; i++) if (All[i].id == id) return i;
            return 0;
        }
    }
}
