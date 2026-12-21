using UnityEngine;

namespace Slipline
{
    /// <summary>
    /// PLACEHOLDER car body for the physics milestone: correctly sized and with working wheels,
    /// steering and suspension, but simple shapes. It is deliberately plain so it cannot be
    /// mistaken for final art; the detailed car model replaces it in Stage 6 (see unity/BUGS.md).
    ///
    /// Hierarchy: root (moved by VehicleController) → Body (rolls and pitches) → panels;
    /// root → Wheel pivots (steer and spin) → tyre meshes.
    /// </summary>
    public static class CarRig
    {
        public static void Build(VehicleController car, Color paint)
        {
            var t = car.tuning;
            float L = t.bodyLength, W = t.bodyWidth, H = t.bodyHeight, r = t.wheelRadius;
            float wb = t.parameters.Wheelbase;
            float cgF = t.parameters.cgToFront, cgR = t.parameters.cgToRear;

            var paintMat = MaterialLibrary.Lit(paint, 0.75f, 0.35f);
            var glassMat = MaterialLibrary.Lit(new Color(0.06f, 0.08f, 0.1f), 0.9f);
            var trimMat = MaterialLibrary.Lit(new Color(0.05f, 0.05f, 0.06f), 0.3f);
            var tyreMat = MaterialLibrary.Lit(new Color(0.06f, 0.06f, 0.06f), 0.15f);
            var rimMat = MaterialLibrary.Lit(new Color(0.75f, 0.76f, 0.78f), 0.8f, 0.9f);
            var headMat = MaterialLibrary.Emissive(new Color(1f, 0.97f, 0.9f), 1.5f);
            var tailMat = MaterialLibrary.Emissive(new Color(1f, 0.08f, 0.05f), 2f);

            var body = new GameObject("Body").transform;
            body.SetParent(car.transform, false);
            body.localPosition = new Vector3(0f, 0f, 0f);
            car.body = body;

            // centre of the body relative to the centre of gravity (overhangs differ front/rear)
            float frontOverhang = (L - wb) * 0.52f;
            float zCentre = (cgF + frontOverhang) - L * 0.5f;
            float floor = r * 0.55f;
            Box(body, "Lower", new Vector3(0, floor + H * 0.22f, zCentre), new Vector3(W, H * 0.4f, L), paintMat);
            Box(body, "Cabin", new Vector3(0, floor + H * 0.55f, zCentre - L * 0.06f), new Vector3(W * 0.82f, H * 0.32f, L * 0.46f), glassMat);
            Box(body, "Roof", new Vector3(0, floor + H * 0.715f, zCentre - L * 0.08f), new Vector3(W * 0.78f, 0.04f, L * 0.36f), paintMat);
            Box(body, "Splitter", new Vector3(0, floor + 0.02f, zCentre + L * 0.5f - 0.1f), new Vector3(W * 0.96f, 0.05f, 0.22f), trimMat);
            Box(body, "HeadL", new Vector3(-W * 0.33f, floor + H * 0.3f, zCentre + L * 0.5f + 0.005f), new Vector3(W * 0.22f, 0.07f, 0.02f), headMat);
            Box(body, "HeadR", new Vector3(W * 0.33f, floor + H * 0.3f, zCentre + L * 0.5f + 0.005f), new Vector3(W * 0.22f, 0.07f, 0.02f), headMat);
            Box(body, "TailL", new Vector3(-W * 0.34f, floor + H * 0.33f, zCentre - L * 0.5f - 0.005f), new Vector3(W * 0.24f, 0.07f, 0.02f), tailMat);
            Box(body, "TailR", new Vector3(W * 0.34f, floor + H * 0.33f, zCentre - L * 0.5f - 0.005f), new Vector3(W * 0.24f, 0.07f, 0.02f), tailMat);
            Box(body, "Wing", new Vector3(0, floor + H * 0.47f, zCentre - L * 0.47f), new Vector3(W * 0.8f, 0.03f, 0.18f), trimMat);

            float tw = t.trackWidth * 0.5f;
            car.frontWheels = new[] { Wheel(car.transform, "WheelFL", new Vector3(-tw, r, cgF), r, tyreMat, rimMat),
                                      Wheel(car.transform, "WheelFR", new Vector3(tw, r, cgF), r, tyreMat, rimMat) };
            car.rearWheels = new[] { Wheel(car.transform, "WheelRL", new Vector3(-tw, r, -cgR), r, tyreMat, rimMat),
                                     Wheel(car.transform, "WheelRR", new Vector3(tw, r, -cgR), r, tyreMat, rimMat) };
        }

        static Transform Box(Transform parent, string name, Vector3 pos, Vector3 size, Material m)
        {
            var g = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Object.Destroy(g.GetComponent<Collider>());
            g.name = name;
            g.transform.SetParent(parent, false);
            g.transform.localPosition = pos;
            g.transform.localScale = size;
            g.GetComponent<MeshRenderer>().sharedMaterial = m;
            return g.transform;
        }

        static Transform Wheel(Transform parent, string name, Vector3 pos, float r, Material tyre, Material rim)
        {
            var pivot = new GameObject(name).transform;
            pivot.SetParent(parent, false);
            pivot.localPosition = pos;
            var tyreT = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Object.Destroy(tyreT.GetComponent<Collider>());
            tyreT.transform.SetParent(pivot, false);
            tyreT.transform.localRotation = Quaternion.Euler(0, 0, 90); // cylinder axis (Y) → axle (X)
            tyreT.transform.localScale = new Vector3(r * 2f, 0.13f, r * 2f);
            tyreT.GetComponent<MeshRenderer>().sharedMaterial = tyre;
            // a spoke bar so rotation is visible
            var spoke = Box(pivot, "Spoke", Vector3.zero, new Vector3(0.27f, r * 1.3f, 0.07f), rim);
            spoke.localPosition = new Vector3(pos.x < 0 ? -0.006f : 0.006f, 0, 0);
            return pivot;
        }
    }
}
