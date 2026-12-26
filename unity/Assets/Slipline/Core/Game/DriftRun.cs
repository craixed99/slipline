using System;

namespace Slipline.Core
{
    public enum RunPhase { Countdown, Driving, Crashed }

    /// <summary>
    /// The rules of a run, engine-free so the tests can play whole runs with a bot: drive as far and score as much as you
    /// can, lap after lap. A crash or stalling ends the run; scraping along a wall, running on the grass for a moment or
    /// spinning out loses the drift in progress.
    /// </summary>
    public sealed class DriftRun
    {
        public const float CountdownTime = 3f;
        public const float GrassFailTime = 0.35f;
        /// <summary>Scraping along a wall for this long (s) loses the drift; a short touch does not.</summary>
        public const float ScrapeFailTime = 0.3f;
        public const float SpinDeg = 100f;
        public const float StallSpeed = 2.5f, StallTime = 1.2f;

        public readonly DriveSession session;
        public readonly DriftScorer scorer = new DriftScorer();
        public readonly float startS;
        /// <summary>On a closed road: its length (0 = it never comes round again), and where the line across it is.</summary>
        public float lapLength, lineS;
        /// <summary>Laps completed, and the time of the last one (s).</summary>
        public int laps;
        public float lapTime;
        float lapStart;

        public RunPhase phase = RunPhase.Countdown;
        public float countdown = CountdownTime;
        /// <summary>Driving time (s), from the end of the countdown.</summary>
        public float time;
        public float topSpeed;
        public string endReason = "";

        float grassTime, stallTime;
        bool spinFlag;
        float halfLength = 2.3f, halfWidth = 0.95f;

        public DriftRun(DriveSession session, float startS) { this.session = session; this.startS = startS; }

        public void SetBody(float length, float width)
        {
            halfLength = length * 0.5f; halfWidth = width * 0.5f;
            session.bodyLength = length; session.bodyWidth = width;
        }

        public float Distance => MathF.Max(0f, session.q.s - startS);
        public bool Controllable => phase == RunPhase.Driving;
        public bool Over => phase == RunPhase.Crashed;

        /// <summary>Metres between the car body and the nearer road edge (negative = over it).</summary>
        public float EdgeDistance()
        {
            var car = session.car; var q = session.q;
            float rel = MathF.Abs(WrapAngle(car.theta - q.heading));
            float extent = halfWidth * MathF.Abs(MathF.Cos(rel)) + halfLength * MathF.Abs(MathF.Sin(rel));
            return q.half - MathF.Abs(q.lateral) - extent;
        }

        /// <summary>Call once per physics step, after the session has stepped.</summary>
        public void Step(float dt)
        {
            var car = session.car;
            if (phase == RunPhase.Countdown)
            {
                countdown -= dt;
                if (countdown <= 0f) { countdown = 0f; phase = RunPhase.Driving; }
                return;
            }
            if (phase != RunPhase.Driving) return;

            time += dt;
            topSpeed = MathF.Max(topSpeed, car.speed);
            if (lapLength > 0f && session.q.s >= lineS + (laps + 1) * lapLength) { laps++; lapTime = time - lapStart; lapStart = time; }
            scorer.Update(dt, car.DriftDeg, car.speed, EdgeDistance(), !session.onGrass && !session.touching);

            if (session.onGrass) { grassTime += dt; if (grassTime > GrassFailTime) scorer.Fail("OFF TRACK"); }
            else grassTime = 0f;
            if (session.touching && session.scrapeTime > ScrapeFailTime) scorer.Fail("SCRAPED");

            if (car.DriftDeg > SpinDeg && car.speed > 5f)
            {
                if (!spinFlag) { spinFlag = true; scorer.Fail("SPIN OUT"); }
            }
            else if (car.DriftDeg < 60f) spinFlag = false;

            stallTime = car.speed < StallSpeed && Distance > 40f ? stallTime + dt : 0f;
            bool stalled = stallTime > StallTime;

            if (session.offRoad || stalled)
            {
                endReason = session.hitWall ? "CRASHED" : session.offRoad ? "OFF ROAD" : "STALLED";
                scorer.Fail(endReason);
                phase = RunPhase.Crashed;
            }
        }

        static float WrapAngle(float a)
        {
            while (a > MathF.PI) a -= 2f * MathF.PI;
            while (a < -MathF.PI) a += 2f * MathF.PI;
            return a;
        }
    }
}
