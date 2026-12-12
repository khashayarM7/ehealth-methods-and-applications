using UnityEditor;
using UnityEngine;

namespace HealthChoices.EditorTools
{
    /// <summary>Import settings for the art and sound in Resources (backgrounds, portraits, icons, audio).</summary>
    public class AssetImport : AssetPostprocessor
    {
        void OnPreprocessTexture()
        {
            var p = assetPath.Replace('\\', '/');
            if (!p.Contains("/Resources/")) return;
            var ti = (TextureImporter)assetImporter;
            if (p.Contains("/Backgrounds/"))
            {
                ti.textureType = TextureImporterType.Sprite; ti.mipmapEnabled = false; ti.maxTextureSize = 2048;
                ti.textureCompression = TextureImporterCompression.CompressedHQ; ti.wrapMode = TextureWrapMode.Clamp;
            }
            else if (p.Contains("/Portraits/") || p.Contains("/Icons/"))
            {
                ti.textureType = TextureImporterType.Sprite; ti.mipmapEnabled = false; ti.alphaIsTransparency = true; ti.spriteImportMode = SpriteImportMode.Single;
                ti.maxTextureSize = 1024; ti.textureCompression = TextureImporterCompression.CompressedHQ; ti.wrapMode = TextureWrapMode.Clamp;
                if (p.Contains("/Portraits/")) { ti.textureCompression = TextureImporterCompression.Compressed; ti.crunchedCompression = true; ti.compressionQuality = 70; } // flat vector art: crunch keeps 100+ frames small
            }
            ti.isReadable = false;
        }

        void OnPreprocessModel()
        {
            var p = assetPath.Replace('\\', '/');
            if (!p.Contains("/Resources/Characters/")) return;
            var mi = (ModelImporter)assetImporter;
            mi.animationType = ModelImporterAnimationType.Legacy; // played by name (idle, walk, sit...) with the Animation component
            mi.importAnimation = true;
            mi.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            mi.importCameras = false; mi.importLights = false;
        }

        void OnPreprocessAudio()
        {
            var p = assetPath.Replace('\\', '/');
            if (p.Contains("/Resources/Voice/"))
            {
                // ~200 short dialogue clips: mono, compressed in memory, decoded while playing (small build, fast load)
                var vi = (AudioImporter)assetImporter;
                var vs = vi.defaultSampleSettings;
                vs.loadType = AudioClipLoadType.CompressedInMemory;
                vs.compressionFormat = AudioCompressionFormat.Vorbis; vs.quality = 0.45f;
                vs.sampleRateSetting = AudioSampleRateSetting.OverrideSampleRate; vs.sampleRateOverride = 32000;
                vi.defaultSampleSettings = vs;
                vi.forceToMono = true; vi.loadInBackground = false;
                return;
            }
            if (!p.Contains("/Resources/Audio/")) return;
            var ai = (AudioImporter)assetImporter;
            var s = ai.defaultSampleSettings;
            var longClip = System.IO.Path.GetFileName(p).StartsWith("amb_") || System.IO.Path.GetFileName(p).StartsWith("music_");
            s.loadType = longClip ? AudioClipLoadType.Streaming : AudioClipLoadType.DecompressOnLoad;
            s.compressionFormat = AudioCompressionFormat.Vorbis; s.quality = 0.6f;
            ai.defaultSampleSettings = s;
            ai.forceToMono = false;
        }
    }
}
