using UnityEditor;
using UnityEngine;

namespace GhostTag.EditorTools
{
    /// <summary>
    /// Mobile import rules for everything under Assets/Art:
    /// - our own GT_ models: no embedded materials (prefabs use the shared palette material), no animation, no cameras/lights
    /// - third-party models (Kenney): keep their materials, generate no lightmap UVs unless static environment
    /// - textures: ASTC on Android, capped at 1024 (palettes 256, point-filtered, no mips)
    /// </summary>
    public class ArtImportRules : AssetPostprocessor
    {
        void OnPreprocessModel()
        {
            if (!assetPath.StartsWith("Assets/Art/")) return;
            var m = (ModelImporter)assetImporter;
            m.importCameras = false;
            m.importLights = false;
            m.globalScale = 1f;
            m.meshCompression = ModelImporterMeshCompression.Medium;
            m.isReadable = false;
            m.optimizeMeshPolygons = m.optimizeMeshVertices = true;
            bool ours = System.IO.Path.GetFileName(assetPath).StartsWith("GT_");
            if (ours)
            {
                m.materialImportMode = ModelImporterMaterialImportMode.None;
                m.importAnimation = false;
                m.animationType = ModelImporterAnimationType.None;
            }
            bool environment = assetPath.Contains("/Environments/");
            m.generateSecondaryUV = environment;

            // Kenney characters: generic rig. Mini Characters share clips from male-a; the Graveyard ghost has its own.
            if (assetPath.Contains("/Kenney/MiniCharacters/") || assetPath.EndsWith("/character-ghost.fbx"))
            {
                m.animationType = ModelImporterAnimationType.Generic;
                m.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                m.importAnimation = assetPath.EndsWith(AnimSource + ".fbx") || assetPath.EndsWith("/character-ghost.fbx");
            }
            else if (assetPath.Contains("/Kenney/"))
            {
                m.importAnimation = false;
                m.animationType = ModelImporterAnimationType.None;
            }
        }

        public const string AnimSource = "character-male-a";
        static readonly string[] Looping = { "idle", "walk", "sprint", "fall", "emote-yes" };

        void OnPreprocessAnimation()
        {
            if (!assetPath.Contains("/Kenney/MiniCharacters/") && !assetPath.EndsWith("/character-ghost.fbx")) return;
            var m = (ModelImporter)assetImporter;
            var clips = m.defaultClipAnimations;
            foreach (var c in clips)
            {
                var parts = c.name.Split('|');          // "root|idle|Animation Base Layer" -> "idle"
                c.name = parts.Length >= 2 ? parts[1] : c.name;
                c.loopTime = System.Array.IndexOf(Looping, c.name) >= 0;
            }
            m.clipAnimations = clips;
        }

        void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith("Assets/Art/")) return;
            var t = (TextureImporter)assetImporter;
            bool palette = assetPath.Contains("Palette") || assetPath.ToLower().Contains("colormap");
            if (palette)
            {
                t.filterMode = FilterMode.Point;
                t.mipmapEnabled = false;
                t.maxTextureSize = 512;
                t.textureCompression = TextureImporterCompression.Uncompressed;
            }
            else
            {
                t.maxTextureSize = 1024;
            }
            var android = t.GetPlatformTextureSettings("Android");
            android.overridden = true;
            android.maxTextureSize = palette ? 512 : 1024;
            android.format = palette ? TextureImporterFormat.RGBA32 : TextureImporterFormat.ASTC_6x6;
            t.SetPlatformTextureSettings(android);
            if (assetPath.Contains("/VFX/")) { t.alphaIsTransparency = true; t.wrapMode = TextureWrapMode.Clamp; }
        }
    }
}
