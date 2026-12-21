using Slipline.Core;
using UnityEngine;

namespace Slipline
{
    /// <summary>
    /// Inspector-editable handling for one car. Create with Assets → Create → Slipline → Vehicle Tuning.
    /// The values are plain <see cref="VehicleParams"/>, so the same numbers drive the .NET physics tests.
    /// Edits made while playing apply immediately, because the simulation reads this object every step.
    /// </summary>
    [CreateAssetMenu(menuName = "Slipline/Vehicle Tuning", fileName = "VehicleTuning")]
    public class VehicleTuning : ScriptableObject
    {
        public string displayName = "Kestrel S";
        public VehicleParams parameters = new VehicleParams();

        [Header("Visual proportions (m)")]
        public float bodyLength = 4.79f;
        public float bodyWidth = 1.90f;
        public float bodyHeight = 1.43f;
        public float wheelRadius = 0.345f;
        public float trackWidth = 1.60f;

        /// <summary>Used when no tuning asset is assigned (e.g. in a freshly generated scene).</summary>
        public static VehicleTuning CreateDefault()
        {
            var t = CreateInstance<VehicleTuning>();
            t.name = "Kestrel S (default)";
            return t;
        }
    }
}
