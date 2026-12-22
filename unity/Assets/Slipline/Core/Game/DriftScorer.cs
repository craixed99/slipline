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
    /// Drift scoring, ported from the web game.
    ///
    /// While drifting, points accrue into a pending pot from drift angle, speed, consistency (a steady
    /// angle beats see-sawing), drift duration and proximity to the road edge. When the drift ends the
    /// pot is banked, times the multiplier. The multiplier grows with continuous drift time and
    /// survives short gaps between drifts (a chain across consecutive corners). Losing control throws
    /// the pending pot away and resets the chain: risk against reward.
    /// </summary>
    public sealed class DriftScorer
    {
        public const float DriftMinDeg = 13f;
        public const float BankDelay = 0.75f;  // seconds out of drift before banking
        public const float ChainWindow = 2.2f; // seconds out of drift before the multiplier resets
        public const float MultStep = 1.6f;    // seconds of drift per multiplier step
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
        /// <summary>The pending pot as it would bank now.</summary>
        public int PendingValue => (int)MathF.Round(pending * mult);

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
                pending += 140f * angleF * speedF * prox * consistency * durationF * dt;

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
                if (outTime > ChainWindow && mult > 1)
                {
                    mult = 1; chainDrift = 0f;
                    Push(ScoreEventType.ChainEnd);
                }
                if (outTime > ChainWindow) chainDrift = MathF.Max(0f, chainDrift - dt);
            }
        }

        /// <summary>Banks the pending pot now (used at the finish line).</summary>
        public void Bank()
        {
            if (pending <= 0f) return;
            int amount = PendingValue;
            total += amount;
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

        /// <summary>Lost control: the pending pot and the chain are gone.</summary>
        public void Fail(string reason)
        {
            int lost = PendingValue;
            if (pending > 0f || mult > 1) events.Add(new ScoreEvent { type = ScoreEventType.Fail, amount = lost, mult = mult, label = reason });
            pending = 0f; mult = 1; chainDrift = 0f; driftTime = 0f;
            closeTime = 0f; closeFlag = false; drifting = false; outTime = 99f;
        }

        void Push(ScoreEventType t) => events.Add(new ScoreEvent { type = t, mult = mult });
    }
}
