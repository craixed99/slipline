using Slipline.Core;
using UnityEngine;

namespace Slipline
{
    /// <summary>
    /// Start line, and for start-to-finish runs a chequered finish line under a gantry with a
    /// "FINISH" banner. Built once per run from the road's centreline.
    /// </summary>
    public static class CourseMarkers
    {
        static Texture2D checker;
        static Material checkerMat, postMat, bannerMat;

        public static GameObject Create(TrackPath track, float startS, float finishS)
        {
            Materials();
            var root = new GameObject("CourseMarkers");
            Line(root.transform, track, startS, 1.2f, "StartLine");
            if (finishS > 0f)
            {
                Line(root.transform, track, finishS, 2.4f, "FinishLine");
                Gantry(root.transform, track, finishS);
            }
            return root;
        }

        static void Materials()
        {
            if (checkerMat != null) return;
            checker = new Texture2D(16, 4, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Repeat, name = "Checker" };
            for (int y = 0; y < 4; y++)
                for (int x = 0; x < 16; x++)
                    checker.SetPixel(x, y, ((x + y) & 1) == 0 ? new Color(0.95f, 0.95f, 0.95f) : new Color(0.08f, 0.08f, 0.09f));
            checker.Apply();
            checkerMat = MaterialLibrary.Lit(Color.white, 0.35f, 0f, checker);
            postMat = MaterialLibrary.Lit(new Color(0.16f, 0.17f, 0.19f), 0.5f, 0.6f);
            bannerMat = MaterialLibrary.Emissive(new Color(1f, 0.69f, 0.13f), 0.6f);
        }

        /// <summary>A painted line across the road, <paramref name="depth"/> metres long.</summary>
        static void Line(Transform parent, TrackPath track, float s, float depth, string name)
        {
            var p = track.PointAt(s);
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = name;
            Object.Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            float yaw = 90f - p.heading * Mathf.Rad2Deg;
            // tilted to the road's grade on the downhill level
            float pitch = Mathf.Atan(track.Grade(s)) * Mathf.Rad2Deg;
            go.transform.SetPositionAndRotation(new Vector3(p.x, track.Z(s) + 0.035f, p.y), Quaternion.Euler(0f, yaw, 0f) * Quaternion.Euler(90f - pitch, 0f, 0f));
            float width = track.Get(Mathf.Clamp((int)s, track.BaseIndex, track.EndIndex - 1)).half * 2f;
            go.transform.localScale = new Vector3(width, depth, 1f);
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = checkerMat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            // checker squares about 0.6 m
            var mpb = new MaterialPropertyBlock();
            mpb.SetVector("_BaseMap_ST", new Vector4(width / 9.6f, depth / 2.4f, 0f, 0f));
            r.SetPropertyBlock(mpb);
        }

        static void Gantry(Transform parent, TrackPath track, float s)
        {
            var p = track.PointAt(s);
            float half = track.Get(Mathf.Clamp((int)s, track.BaseIndex, track.EndIndex - 1)).half + 2.2f;
            var root = new GameObject("FinishGantry").transform;
            root.SetParent(parent, false);
            root.SetPositionAndRotation(new Vector3(p.x, track.Z(s), p.y), Quaternion.Euler(0f, 90f - p.heading * Mathf.Rad2Deg, 0f));
            Box(root, new Vector3(-half, 3.2f, 0f), new Vector3(0.45f, 6.4f, 0.45f), postMat);
            Box(root, new Vector3(half, 3.2f, 0f), new Vector3(0.45f, 6.4f, 0.45f), postMat);
            Box(root, new Vector3(0f, 6.3f, 0f), new Vector3(half * 2f + 0.45f, 0.35f, 0.5f), postMat);
            Box(root, new Vector3(0f, 5.4f, 0f), new Vector3(half * 1.3f, 1.5f, 0.2f), bannerMat);
            // "FINISH" lettering would need a font mesh; a chequered strip on the banner reads as a finish
            var strip = Box(root, new Vector3(0f, 5.4f, -0.12f), new Vector3(half * 1.2f, 0.9f, 0.02f), checkerMat);
            var mpb = new MaterialPropertyBlock();
            mpb.SetVector("_BaseMap_ST", new Vector4(half * 1.2f / 9.6f * 1.6f, 0.9f / 2.4f * 1.6f, 0f, 0f));
            strip.GetComponent<MeshRenderer>().SetPropertyBlock(mpb);
        }

        static GameObject Box(Transform parent, Vector3 pos, Vector3 size, Material m)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Object.Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = size;
            go.GetComponent<MeshRenderer>().sharedMaterial = m;
            return go;
        }
    }
}
