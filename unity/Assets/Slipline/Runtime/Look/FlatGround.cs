using UnityEngine;
using UnityEngine.Rendering;

namespace Slipline
{
    /// <summary>
    /// The map "Test": bare, flat concrete that goes on in every direction. It is one mesh, wide enough to reach into the haze,
    /// which moves along with the car in steps of a whole pattern, so that the ground seems to stand still.
    /// </summary>
    public sealed class FlatGround : MonoBehaviour
    {
        const string Folder = "Slipline/";
        /// <summary>The pattern on the ground repeats after this many metres (Period in Ground.shader).</summary>
        const float Period = 240f;
        /// <summary>From the middle of the mesh to its edge (m). The car is at most half a period away from the middle, and the
        /// camera sees 700 m.</summary>
        const float Reach = 840f;
        const int Fields = 14;
        /// <summary>One picture of the concrete's grain covers this many metres; whole pictures have to fit into a period.</summary>
        const float Grain = 8f;

        public static FlatGround Create()
        {
            var go = new GameObject("Flat ground");
            var ground = go.AddComponent<FlatGround>();
            var at = new Vector3[(Fields + 1) * (Fields + 1)];
            var triangles = new int[Fields * Fields * 6];
            for (int i = 0; i < at.Length; i++)
                at[i] = new Vector3(i % (Fields + 1) * (2f * Reach / Fields) - Reach, 0f, i / (Fields + 1) * (2f * Reach / Fields) - Reach);
            for (int i = 0, z = 0; z < Fields; z++)
                for (int x = 0; x < Fields; x++, i += 6)
                {
                    int a = z * (Fields + 1) + x, b = a + Fields + 1;
                    triangles[i] = a; triangles[i + 1] = b; triangles[i + 2] = a + 1;
                    triangles[i + 3] = a + 1; triangles[i + 4] = b; triangles[i + 5] = b + 1;
                }
            var mesh = new Mesh { name = "Flat ground", vertices = at, triangles = triangles };
            mesh.RecalculateBounds();
            go.AddComponent<MeshFilter>().sharedMesh = mesh;

            var material = new Material(Resources.Load<Shader>(Folder + "Test/Ground")) { name = "Concrete" };
            material.SetTexture("_BaseMap", Resources.Load<Texture2D>(TownWorld.Folder + "asphalt"));
            material.SetFloat("_UvScale", 1f / Grain);
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return ground;
        }

        /// <summary>Tells where the car is.</summary>
        public void Follow(Vector3 car) =>
            transform.position = new Vector3(Mathf.Round(car.x / Period) * Period, 0f, Mathf.Round(car.z / Period) * Period);
    }
}
