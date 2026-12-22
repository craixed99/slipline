using System;
using System.Collections.Generic;

namespace Slipline.Core
{
    public enum ScoreEventType { DriftStart, Multiplier, Bank, Fail, Close, ChainEnd }

    public struct ScoreEvent
    {
        public ScoreEventType type;
        public int amount, mult;
        public string label;
    }

    /// <summary>
    /// Drift scoring, Drifto style (docs/drifto-reference.md).
    ///
    /// While drifting, points count straight into the total, live, from drift angle, speed, consistency
    /// (a steady angle beats see-sawing), drift duration and proximity to the road edge, times the
    /// multiplier. The multiplier rises slowly with drift time (x2 after 4 s, x3 after 12 s, x4 after 24 s)
    /// and survives short gaps between drifts (a chain across consecutive corners); after a longer gap it
    /// steps down one level at a time. Losing control keeps
    /// the points but resets the multiplier. `pending` is the current drift's points, for the HUD and the
    /// end-of-drift label.
    /// </summary>
    public sealed class DriftScorer
    {
        public const float DriftMinDeg = 13f;
        public const float BankDelay = 0.75f;  // seconds out of drift before banking
        public const float ChainWindow = 2.2f; // seconds out of drift before the multiplier resets
        public const float MultStepBase = 4f;  // seconds of drift from x1 to x2; each later step takes 4 s more
        public const int MaxMult = 10;

        public long total;
        public float pending;
        public int mult = 1;
        public bool drifting;
        public float driftTime, chainDrift, outTime = 99f, closeTime, angleEma, jitter, consistency = 1f;
        public float longestDrift;
        public int bestMult = 1, driftCount;
        public long bestBank;
        public readonly List<ScoreEvent> events = new List<ScoreEvent>();
        bool closeFlag;
        float lastAngle;

        /// <summary>Progress (0..1) toward the next multiplier step.</summary>
        public float MultProgress => mult >= MaxMult ? 1f : chainDrift / MultStep;
        /// <summary>Seconds of drift for the next multiplier step.</summary>
        public float MultStep => MultStepBase * mult;
        /// <summary>Points scored in the current drift (already in the total).</summary>
        public int PendingValue => (int)MathF.Round(pending);
        float carry;

        /// <param name="driftDeg">Drift angle, degrees (absolute).</param>
        /// <param name="speed">m/s.</param>
        /// <param name="edgeDist">Metres between the car body and the road edge (negative = over it).</param>
        /// <param name="onRoad">False on the grass: no scoring.</param>
        public void Update(float dt, float driftDeg, float speed, float edgeDist, bool onRoad)
        {
            bool isDrift = driftDeg >= DriftMinDeg && speed > 8f && onRoad;
            float dAng = MathF.Abs(driftDeg - lastAngle) / MathF.Max(dt, 1e-4f);
            lastAngle = driftDeg;

            if (isDrift)
            {
                if (!drifting)
                {
                    drifting = true;
                    if (outTime > BankDelay || pending == 0f) { driftTime = 0f; closeTime = 0f; jitter = 0f; angleEma = driftDeg; }
                    Push(ScoreEventType.DriftStart);
                }
                outTime = 0f;
                driftTime += dt;
                longestDrift = MathF.Max(longestDrift, driftTime);

                jitter += (MathF.Min(dAng, 200f) - jitter) * MathF.Min(1f, dt * 3f);
                angleEma += (driftDeg - angleEma) * MathF.Min(1f, dt * 4f);
                consistency = MathF.Max(0.7f, MathF.Min(1.25f, 1.3f - jitter / 70f));

                float angleF = MathF.Min(1.35f, (MathF.Min(driftDeg, 70f) - 8f) / 32f);
                float speedF = MathF.Max(0.3f, speed / 24f);
                float prox = 1f;
                if (edgeDist < 1.4f)
                {
                    prox = 1f + MathF.Min(1f, (1.4f - MathF.Max(0f, edgeDist)) / 1.4f);
                    closeTime += dt;
                    if (!closeFlag && closeTime > 0.2f) { closeFlag = true; Push(ScoreEventType.Close); }
                }
                float durationF = 1f + MathF.Min(1f, driftTime / 6f) * 0.5f;
                float gain = 140f * angleF * speedF * prox * consistency * durationF * dt * mult;
                pending += gain;
                carry += gain;
                long whole = (long)carry;
                total += whole; carry -= whole;

                chainDrift += dt * (prox > 1f ? 1.4f : 1f);
                if (chainDrift >= MultStep && mult < MaxMult)
                {
                    chainDrift -= MultStep;
                    mult++;
                    bestMult = Math.Max(bestMult, mult);
                    events.Add(new ScoreEvent { type = ScoreEventType.Multiplier, mult = mult });
                }
            }
            else
            {
                drifting = false;
                outTime += dt;
                if (pending > 0f && outTime > BankDelay) Bank();
                // like Drifto: out of a drift too long, the multiplier steps down one level at a time
                if (outTime > ChainWindow && mult > 1)
                {
                    mult--; chainDrift = 0f;
                    outTime = ChainWindow * 0.5f; // the next step down comes after half a window more
                    Push(ScoreEventType.ChainEnd);
                }
                if (outTime > ChainWindow) chainDrift = MathF.Max(0f, chainDrift - dt);
            }
        }

        /// <summary>Ends the current drift's tally (its points are already in the total): label and event.</summary>
        public void Bank()
        {
            if (pending <= 0f) return;
            int amount = PendingValue;
            driftCount++;
            bestBank = Math.Max(bestBank, amount);
            string label = "DRIFT";
            if (closeTime > 0.8f) label = "EDGE MASTER";
            else if (driftTime > 5f) label = "ENDLESS DRIFT";
            else if (driftTime > 3f) label = "LONG DRIFT";
            else if (consistency > 1.15f && driftTime > 1.5f) label = "CLEAN DRIFT";
            else if (angleEma > 42f) label = "DEEP ANGLE";
            else if (amount > 2000) label = "GREAT DRIFT";
            else if (amount < 150) label = "NICE";
            events.Add(new ScoreEvent { type = ScoreEventType.Bank, amount = amount, mult = mult, label = label });
            pending = 0f; closeTime = 0f; closeFlag = false; driftTime = 0f;
        }

        /// <summary>Lost control: the points stay, the multiplier chain is gone.</summary>
        public void Fail(string reason)
        {
            if (pending > 0f || mult > 1) events.Add(new ScoreEvent { type = ScoreEventType.Fail, amount = 0, mult = mult, label = reason });
            pending = 0f; mult = 1; chainDrift = 0f; driftTime = 0f;
            closeTime = 0f; closeFlag = false; drifting = false; outTime = 99f;
        }

        void Push(ScoreEventType t) => events.Add(new ScoreEvent { type = t, mult = mult });
    }
}
