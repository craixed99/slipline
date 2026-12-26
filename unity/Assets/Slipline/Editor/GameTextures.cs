using UnityEditor;
using UnityEngine;

namespace Slipline.EditorTools
{
    /// <summary>
    /// Import settings for the textures of the town (made by tools/build-town) and of the cars (tools/build-car), so that no
    /// .meta files are needed: compressed for phones, with smaller copies for the distance, and sharp at the flat angle at
    /// which a driver sees the street.
    /// </summary>
    public sealed class GameTextures : AssetPostprocessor
    {
        public const string Town = ProjectSetup.Root + "/Resources/Slipline/Town/", Cars = ProjectSetup.Root + "/Resources/Slipline/Cars/";
        /// <summary>The platforms the game is built for, as the importer calls them.</summary>
        static readonly string[] Platforms = { "WebGL", "iPhone" };

        public override uint GetVersion() => 2;

        /// <summary>
        /// The car's paint has thin panel gaps and soft shading; the town's atlas and leaves have fine edges and an alpha
        /// channel; the others are plain surfaces.
        /// </summary>
        static TextureImporterFormat Format(string path) =>
            path.StartsWith(Cars) ? TextureImporterFormat.ASTC_5x5 :
            path.EndsWith("/atlas.png") || path.EndsWith("/leaf.png") ? TextureImporterFormat.ASTC_6x6 : TextureImporterFormat.ASTC_8x8;

        void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(Town) && !assetPath.StartsWith(Cars)) return;
            var t = (TextureImporter)assetImporter;
            bool leaves = assetPath.EndsWith("/leaf.png");
            t.textureType = TextureImporterType.Default;
            t.sRGBTexture = true;
            t.alphaSource = TextureImporterAlphaSource.FromInput;
            t.alphaIsTransparency = false; // the colours under the holes are already painted
            t.mipmapEnabled = true;
            t.mipmapFilter = TextureImporterMipFilter.KaiserFilter;
            t.mipMapsPreserveCoverage = leaves; // or trees and fences would thin out in the distance
            t.alphaTestReferenceValue = 0.5f;
            t.wrapMode = TextureWrapMode.Repeat;
            t.filterMode = FilterMode.Trilinear;
            t.anisoLevel = leaves ? 2 : 8;
            t.maxTextureSize = 2048;
            foreach (var platform in Platforms)
                t.SetPlatformTextureSettings(new TextureImporterPlatformSettings
                {
                    name = platform, overridden = true, maxTextureSize = 2048, format = Format(assetPath), compressionQuality = 100,
                });
        }

        /// <summary>Stops the build if a texture is missing or cannot be imported with these settings.</summary>
        public static void Check(string path)
        {
            if (!Fits(path)) AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            if (!Fits(path)) throw new System.InvalidOperationException("Slipline: " + path + " is missing or has the wrong import settings.");
            var t = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            Debug.Log($"Slipline: texture {System.IO.Path.GetFileName(path)} {t.width}x{t.height} {t.format}, {t.mipmapCount} mip level(s)");
        }

        /// <summary>Whether a texture has been imported with these settings, for the platform being built.</summary>
        static bool Fits(string path)
        {
            if (!(AssetImporter.GetAtPath(path) is TextureImporter t) || !t.mipmapEnabled) return false;
            var target = EditorUserBuildSettings.activeBuildTarget;
            if (target != BuildTarget.WebGL && target != BuildTarget.iOS) return true;
            var s = t.GetPlatformTextureSettings(target == BuildTarget.iOS ? "iPhone" : "WebGL");
            return s.overridden && s.format == Format(path);
        }
    }
}
