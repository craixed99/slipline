namespace Slipline.Core
{
    /// <summary>
    /// What plays behind the menu: the parts of the lap with the longest chains of drifts, one after another, driven by
    /// the <see cref="ShowDriver"/>.
    /// </summary>
    public static class ShowReel
    {
        /// <summary>Where each scene begins and ends (metre of the lap).</summary>
        public static readonly (float from, float to)[] Scenes =
        {
            (2008f, 2182f), (962f, 1312f), (3975f, 4200f), (1495f, 1592f), (218f, 375f), (5032f, 5190f), (2512f, 2632f),
        };

        /// <summary>A scene opens with the car already rolling: as fast as the driver would be there.</summary>
        public static float StartSpeed(VehicleParams p, TrackPath track, int scene) => ShowDriver.SpeedAt(new DriftVehicleSim(p), track, Scenes[scene].from);
    }
}
