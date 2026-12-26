using UnityEditor;
using UnityEngine;

namespace Slipline.EditorTools
{
    /// <summary>
    /// Import settings for the town's textures (made by tools/build-town), so that no .meta files are needed: compressed
    /// for phones, with smaller copies for the distance, and sharp at the flat angle at which a driver sees the street.
    /// </summary>
    public sealed class TownTextures : AssetPostprocessor
    {
        public const string Folder = ProjectSetup.Root + "/Resources/Slipline/Town/";
        /// <summary>The platforms the game is built for, as the importer calls them.</summary>
        static readonly string[] Platforms = { "WebGL", "iPhone" };

        public override uint GetVersion() => 1;

        /// <summary>The atlas and the leaves have fine edges and an alpha channel; the others are plain surfaces.</summary>
        static TextureImporterFormat Format(string path) =>
            path.EndsWith("/atlas.png") || path.EndsWith("/leaf.png") ? TextureImporterFormat.ASTC_6x6 : TextureImporterFormat.ASTC_8x8;

        void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(Folder)) return;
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

        /// <summary>Whether a texture has been imported with these settings, for the platform being built.</summary>
        public static bool Fits(string path)
        {
            if (!(AssetImporter.GetAtPath(path) is TextureImporter t) || !t.mipmapEnabled) return false;
            var target = EditorUserBuildSettings.activeBuildTarget;
            if (target != BuildTarget.WebGL && target != BuildTarget.iOS) return true;
            var s = t.GetPlatformTextureSettings(target == BuildTarget.iOS ? "iPhone" : "WebGL");
            return s.overridden && s.format == Format(path);
        }
    }
}
