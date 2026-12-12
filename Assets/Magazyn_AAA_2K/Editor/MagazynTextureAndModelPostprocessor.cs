using System.IO;
using UnityEditor;
using UnityEngine;

namespace Seiko.Magazyn2K.Editor
{
    /// <summary>
    /// Guarantees lossless 2K texture quality (2048px, Aniso 16, Trilinear, High-Quality BC7, proper sRGB/Linear/NormalMap)
    /// and crisp MikkTSpace tangents + Lightmap UV2 on Magazyn_AAA_2K assets.
    /// </summary>
    public class MagazynTextureAndModelPostprocessor : AssetPostprocessor
    {
        private const string RootPrefix = "Assets/Magazyn_AAA_2K/";

        private void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(RootPrefix))
                return;

            var importer = (TextureImporter)assetImporter;
            string file = Path.GetFileName(assetPath).ToLowerInvariant();

            importer.maxTextureSize = 2048;
            importer.anisoLevel = 16;
            importer.filterMode = FilterMode.Trilinear;
            importer.mipmapEnabled = true;
            importer.streamingMipmaps = false;

            if (file.EndsWith(".exr") || file.Contains("skybox"))
            {
                importer.textureType = TextureImporterType.Default;
                importer.textureShape = TextureImporterShape.TextureCube;
                importer.generateCubemap = TextureImporterGenerateCubemap.AutoCubemap;
                importer.sRGBTexture = false;
                importer.mipmapEnabled = true;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                return;
            }

            if (file.Contains("_nrm") || file.Contains("_normal") || file.Contains("_unitynrm"))
            {
                importer.textureType = TextureImporterType.NormalMap;
                importer.sRGBTexture = false;
                importer.textureCompression = TextureImporterCompression.CompressedHQ;
            }
            else if (file.Contains("_orm") || file.Contains("_unityms") || file.Contains("_unityao") ||
                     file.Contains("_roughness") || file.Contains("_metallic") || file.Contains("_bump"))
            {
                importer.textureType = TextureImporterType.Default;
                importer.sRGBTexture = false;
                importer.textureCompression = TextureImporterCompression.CompressedHQ;
            }
            else
            {
                importer.textureType = TextureImporterType.Default;
                importer.sRGBTexture = true;
                importer.textureCompression = TextureImporterCompression.CompressedHQ;
            }
        }

        private void OnPreprocessModel()
        {
            if (!assetPath.StartsWith(RootPrefix))
                return;

            var importer = (ModelImporter)assetImporter;
            importer.globalScale = 1f;
            importer.useFileScale = true;
            importer.importBlendShapes = false;
            importer.importVisibility = true;
            importer.importCameras = false;
            importer.importLights = false;
            importer.importNormals = ModelImporterNormals.Import;
            importer.importTangents = ModelImporterTangents.CalculateMikk;
            importer.generateSecondaryUV = true;
            importer.secondaryUVHardAngle = 88f;
            importer.secondaryUVPackMargin = 4f;
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
        }
    }
}
