using UnityEngine;

namespace Slipline
{
    /// <summary>
    /// The flash from the exhaust when it pops and bangs (CarAudio calls <see cref="Bang"/> with each one): a
    /// short flame out of each pair of pipes, a glow around it, and a wisp of smoke after the big ones.
    /// The particles live in the car's own space, so the flames stay on the pipes however fast it slides.
    /// </summary>
    public class ExhaustFlames : MonoBehaviour
    {
        static readonly Color Hot = new Color(1f, 0.9f, 0.62f), Flame = new Color(1f, 0.5f, 0.14f), Blue = new Color(0.45f, 0.6f, 1f);

        VehicleController car;
        ParticleSystem flames, smoke;

        public static ExhaustFlames Create(VehicleController car)
        {
            var fx = new GameObject("ExhaustFlames").AddComponent<ExhaustFlames>();
            fx.car = car;
            var template = Resources.Load<Material>("Slipline/Smoke");
            if (template == null) return fx; // TyreEffects warns about it
            var puff = ProceduralTextures.Puff();
            var glow = new Material(template) { mainTexture = puff };
            glow.SetTexture("_BaseMap", puff);
            glow.SetColor("_BaseColor", new Color(3.2f, 3.2f, 3.2f, 1f)); // brighter than white: the middle of a flame burns out, its edge keeps the colour
            glow.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.One); // adds light, darkens nothing
            fx.flames = fx.System("Flames", glow, 40, true);
            var grey = new Material(template) { mainTexture = puff };
            grey.SetTexture("_BaseMap", puff);
            fx.smoke = fx.System("Smoke", grey, 24, false);
            return fx;
        }

        ParticleSystem System(string name, Material material, int max, bool inCar)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.maxParticles = max;
            main.startSpeed = 0f;
            main.simulationSpace = inCar ? ParticleSystemSimulationSpace.Custom : ParticleSystemSimulationSpace.World;
            if (inCar) main.customSimulationSpace = car.transform;
            var emission = ps.emission; emission.enabled = false; // emitted from code
            var shape = ps.shape; shape.enabled = false;
            var fade = ps.colorOverLifetime; fade.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(inCar ? 0.8f : 0.5f, 0.4f), new GradientAlphaKey(0f, 1f) });
            fade.color = g;
            var size = ps.sizeOverLifetime; size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, inCar ? AnimationCurve.Linear(0f, 0.7f, 1f, 1.15f) : AnimationCurve.Linear(0f, 0.5f, 1f, 2.6f));
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.renderMode = inCar ? ParticleSystemRenderMode.Stretch : ParticleSystemRenderMode.Billboard;
            r.lengthScale = 1f; r.velocityScale = 0.055f;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.sharedMaterial = material;
            ps.Play();
            return ps;
        }

        /// <param name="strength">0..1, from a crackle to a full bang.</param>
        public void Bang(float strength)
        {
            var tip = car.Entry != null ? car.Entry.exhaust : Vector3.zero;
            if (flames == null || tip == Vector3.zero) return;
            bool both = strength > 0.6f;
            int one = Random.value < 0.5f ? -1 : 1; // crackles come out of one side at a time
            for (int side = -1; side <= 1; side += 2)
            {
                if (!both && side != one) continue;
                var at = new Vector3(tip.x * side, tip.y, tip.z);
                // a glow, the flame's body, and its hot (sometimes blue) root
                Emit(at + Vector3.back * 0.1f, Vector3.zero, 0.9f * strength + 0.35f, 0.07f, Flame, 0.22f * strength);
                int n = strength > 0.6f ? 3 : 2;
                for (int i = 0; i < n; i++)
                {
                    float far = (0.12f + 0.2f * i) * (0.5f + strength);
                    var speed = new Vector3(Random.Range(-0.5f, 0.5f), Random.Range(0f, 0.7f), -Random.Range(4f, 8f) * (0.5f + strength));
                    Emit(at + Vector3.back * far, speed, (0.3f + 0.24f * strength) * Random.Range(0.8f, 1.2f), Random.Range(0.06f, 0.12f), Flame, 0.85f);
                }
                Emit(at + Vector3.back * 0.08f, Vector3.back * 3f, 0.16f + 0.1f * strength, 0.06f, Random.value < 0.35f ? Blue : Hot, 1f);
                if (!both) continue;
                smoke.Emit(new ParticleSystem.EmitParams
                {
                    position = car.transform.TransformPoint(at + Vector3.back * 0.2f),
                    velocity = new Vector3(car.Sim.vx, 0f, car.Sim.vy) * 0.35f + Vector3.up * 0.5f,
                    startColor = new Color(0.32f, 0.32f, 0.34f, 0.3f), startSize = 0.35f, startLifetime = Random.Range(0.4f, 0.7f),
                    rotation = Random.Range(0f, 360f),
                }, 1);
            }
        }

        void Emit(Vector3 at, Vector3 velocity, float size, float life, Color colour, float alpha)
        {
            colour.a = alpha;
            flames.Emit(new ParticleSystem.EmitParams
            {
                position = at, velocity = velocity, startSize = size, startLifetime = life, startColor = colour,
            }, 1);
        }
    }
}
