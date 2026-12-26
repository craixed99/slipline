using UnityEngine;

namespace Slipline
{
    /// <summary>
    /// Tyre smoke and skid marks from the rear wheels, driven by how hard the rear tyres slide.
    ///  - Smoke: one world-space particle system, emitted per wheel (billowing, rising, fading puffs).
    ///    Brown dust instead when the car is on the grass, and grey dust while it scrapes along a wall.
    ///  - Skid marks: one ring-buffer mesh of quads laid along each rear wheel's path; the oldest
    ///    marks are overwritten, so the cost is fixed (one draw call, fixed vertex count).
    /// Materials come from Resources (Smoke, Skid), made by Slipline → Set Up Project.
    /// </summary>
    public class TyreEffects : MonoBehaviour
    {
        public VehicleController car;

        [Header("Smoke")]
        public int maxParticles = 360;
        [Tooltip("Puffs per second per wheel at full slide.")]
        public float smokeRate = 38f;
        public Color smokeColor = new Color(0.9f, 0.9f, 0.92f, 0.6f);
        public Color dustColor = new Color(0.55f, 0.47f, 0.34f, 0.55f);
        public Color plasterColor = new Color(0.74f, 0.72f, 0.68f, 0.6f);

        [Header("Skid marks")]
        public int maxSegments = 1600;
        public float markWidth = 0.24f;
        public float segmentLength = 0.35f;
        [Range(0f, 1f)] public float markOpacity = 0.75f;

        ParticleSystem smoke;
        readonly float[] emitAcc = new float[2];

        Mesh skidMesh;
        Vector3[] sv; Color32[] sc; Vector2[] suv;
        int nextSeg;
        bool skidDirty;
        readonly Vector3[] lastPos = new Vector3[2];
        readonly Vector3[] lastL = new Vector3[2], lastR = new Vector3[2];
        readonly bool[] marking = new bool[2];
        readonly byte[] lastAlpha = new byte[2];

        public static TyreEffects Create(VehicleController car)
        {
            var go = new GameObject("TyreEffects");
            var fx = go.AddComponent<TyreEffects>();
            fx.car = car;
            fx.Build();
            return fx;
        }

        void Build()
        {
            // ---- smoke
            var smokeGo = new GameObject("Smoke");
            smokeGo.transform.SetParent(transform, false);
            smoke = smokeGo.AddComponent<ParticleSystem>();
            smoke.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = smoke.main;
            main.playOnAwake = false;
            main.loop = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = maxParticles;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.3f, 2.2f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.7f, 1.2f);
            main.startSpeed = 0f;
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.gravityModifier = -0.03f;
            var emission = smoke.emission; emission.enabled = false; // emitted from code
            var shape = smoke.shape; shape.enabled = false;

            var col = smoke.colorOverLifetime; col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.08f), new GradientAlphaKey(0.55f, 0.45f), new GradientAlphaKey(0f, 1f) });
            col.color = grad;

            var size = smoke.sizeOverLifetime; size.enabled = true;
            // small while it passes close to the camera, billowing once it has drifted off to the side
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.4f), new Keyframe(0.2f, 0.8f), new Keyframe(0.5f, 1.9f), new Keyframe(1f, 3.4f)));

            var rot = smoke.rotationOverLifetime; rot.enabled = true;
            rot.z = new ParticleSystem.MinMaxCurve(-0.7f, 0.7f);

            var drag = smoke.limitVelocityOverLifetime; drag.enabled = true;
            drag.drag = 1.6f;
            drag.limit = 50f;

            var pr = smokeGo.GetComponent<ParticleSystemRenderer>();
            pr.renderMode = ParticleSystemRenderMode.Billboard;
            pr.sortMode = ParticleSystemSortMode.YoungestInFront;
            pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            pr.receiveShadows = false;
            var smokeMat = Resources.Load<Material>("Slipline/Smoke");
            if (smokeMat != null)
            {
                smokeMat = new Material(smokeMat);
                var puff = ProceduralTextures.Puff();
                if (smokeMat.HasProperty("_BaseMap")) smokeMat.SetTexture("_BaseMap", puff);
                smokeMat.mainTexture = puff;
                pr.sharedMaterial = smokeMat;
            }
            else Debug.LogWarning("Slipline: Resources/Slipline/Smoke material missing; run Slipline → Set Up Project.");
            smoke.Play();

            // ---- skid marks
            var skidGo = new GameObject("SkidMarks");
            skidGo.transform.SetParent(transform, false);
            skidMesh = new Mesh { name = "SkidMarks" };
            skidMesh.MarkDynamic();
            sv = new Vector3[maxSegments * 4];
            sc = new Color32[maxSegments * 4];
            suv = new Vector2[maxSegments * 4];
            var tris = new int[maxSegments * 6];
            for (int i = 0; i < maxSegments; i++)
            {
                int v = i * 4, t = i * 6;
                // vertices: prevL, prevR, curL, curR (driving direction = +along); faces up
                tris[t] = v; tris[t + 1] = v + 2; tris[t + 2] = v + 1;
                tris[t + 3] = v + 1; tris[t + 4] = v + 2; tris[t + 5] = v + 3;
                suv[v] = new Vector2(0, 0); suv[v + 1] = new Vector2(1, 0); suv[v + 2] = new Vector2(0, 1); suv[v + 3] = new Vector2(1, 1);
            }
            skidMesh.vertices = sv;
            skidMesh.colors32 = sc;
            skidMesh.uv = suv;
            skidMesh.triangles = tris;
            skidMesh.bounds = new Bounds(Vector3.zero, Vector3.one * 100000f); // world-space strips, never culled
            skidGo.AddComponent<MeshFilter>().sharedMesh = skidMesh;
            var mr = skidGo.AddComponent<MeshRenderer>();
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            var skidMat = Resources.Load<Material>("Slipline/Skid");
            if (skidMat != null) mr.sharedMaterial = skidMat;
        }

        void LateUpdate()
        {
            if (car == null || car.Sim == null) return;
            var sim = car.Sim;
            float dt = Time.deltaTime;
            bool grass = car.Session.onGrass, scraping = car.Session.touching;
            // slide intensity from the drift angle (Drifto's smoke starts at 5–6°) and the speed
            float slide = Mathf.Clamp01((sim.DriftDeg - 5f) / 25f);
            float speedK = Mathf.Clamp01((sim.speed - 4f) / 10f);
            float intensity = slide * speedK;
            var vel = new Vector3(sim.vx, 0f, sim.vy);

            for (int w = 0; w < 2; w++)
            {
                var p = RearWheel(w);
                float rate = scraping ? 30f * Mathf.Clamp01(sim.speed / 8f) : grass ? speedK * 22f : intensity * smokeRate;
                emitAcc[w] += rate * dt;
                while (emitAcc[w] >= 1f)
                {
                    emitAcc[w] -= 1f;
                    var ep = new ParticleSystem.EmitParams
                    {
                        position = p + new Vector3(Random.Range(-0.2f, 0.2f), 0.35f, Random.Range(-0.2f, 0.2f)),
                        velocity = vel * 0.18f + new Vector3(Random.Range(-0.8f, 0.8f), Random.Range(0.3f, 0.9f), Random.Range(-0.8f, 0.8f)),
                        startColor = scraping ? plasterColor : grass ? dustColor : smokeColor,
                        applyShapeToPosition = false,
                    };
                    smoke.Emit(ep, 1);
                }
                Skid(w, p, grass ? 0f : intensity);
            }
            if (skidDirty)
            {
                skidMesh.vertices = sv;
                skidMesh.colors32 = sc;
                skidDirty = false;
            }
        }

        Vector3 RearWheel(int w)
        {
            var v = car.visual;
            if (v != null && v.RearWheels.Count > w)
            {
                var p = v.RearWheels[w].position; p.y = car.GroundAt(p); return p;
            }
            var t = car.tuning;
            float x = (w == 0 ? -1f : 1f) * t.trackWidth * 0.5f;
            var q = car.transform.TransformPoint(new Vector3(x, 0f, -t.parameters.cgToRear));
            q.y = car.GroundAt(q);
            return q;
        }

        void Skid(int w, Vector3 p, float intensity)
        {
            const float y = 0.03f;
            p.y = car.GroundAt(p) + y;
            bool on = intensity > 0.12f;
            if (!on) { marking[w] = false; return; }
            byte alpha = (byte)(Mathf.Clamp01(intensity * 1.3f) * markOpacity * 255f);
            if (!marking[w])
            {
                marking[w] = true;
                lastPos[w] = p; lastAlpha[w] = 0;
                Edges(p, car.transform.forward, out lastL[w], out lastR[w]);
                return;
            }
            var d = p - lastPos[w];
            if (d.sqrMagnitude < segmentLength * segmentLength) return;
            if (d.sqrMagnitude > 16f) { marking[w] = false; return; } // put back on the road after a crash
            Edges(p, d.normalized, out var l, out var r);
            int v = nextSeg * 4;
            sv[v] = lastL[w]; sv[v + 1] = lastR[w]; sv[v + 2] = l; sv[v + 3] = r;
            var c0 = new Color32(255, 255, 255, lastAlpha[w]); var c1 = new Color32(255, 255, 255, alpha);
            sc[v] = c0; sc[v + 1] = c0; sc[v + 2] = c1; sc[v + 3] = c1;
            nextSeg = (nextSeg + 1) % maxSegments;
            lastPos[w] = p; lastL[w] = l; lastR[w] = r; lastAlpha[w] = alpha;
            skidDirty = true;
        }

        void Edges(Vector3 p, Vector3 dir, out Vector3 l, out Vector3 r)
        {
            var side = Vector3.Cross(Vector3.up, dir).normalized * (markWidth * 0.5f); // right of travel
            l = p - side; r = p + side;
        }
    }
}
