using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace FlyGame.EditorTools
{
    public static class PurpleAndroidRenderAssets
    {
        internal const string ModelFolder = "Assets/_FlyGame/Art/Models/PurpleAndroid";

        [Serializable]
        private sealed class Palette
        {
            public Entry[] materials = null;
        }

        [Serializable]
        private sealed class Entry
        {
            public string name = null;
            public string color = null;
            public float roughness = 0f;
            public float metallic = 0f;
            public float emission = 0f;
        }

        [MenuItem("FlyGame/紫白机器人/更新模型导入与材质")]
        public static void PrepareMaterials()
        {
            string palettePath = $"{ModelFolder}/材质与色板.json";
            Palette palette = JsonUtility.FromJson<Palette>(File.ReadAllText(palettePath));
            Shader shader = Shader.Find("Standard");
            if (shader == null || palette?.materials == null)
                throw new InvalidOperationException("找不到标准着色器或紫白机器人色板。");

            string materialFolder = $"{ModelFolder}/材质";
            if (!AssetDatabase.IsValidFolder(materialFolder))
                AssetDatabase.CreateFolder(ModelFolder, "材质");
            var materials = new Dictionary<string, Material>();
            foreach (Entry entry in palette.materials)
            {
                if (!ColorUtility.TryParseHtmlString(entry.color, out Color color))
                    throw new InvalidDataException($"色板颜色无效：{entry.name}");
                string path = $"{materialFolder}/{entry.name}.mat";
                Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (material == null)
                {
                    material = new Material(shader) { name = entry.name };
                    AssetDatabase.CreateAsset(material, path);
                }

                material.shader = shader;
                material.color = color;
                material.SetFloat("_Glossiness", 1f - entry.roughness);
                material.SetFloat("_Metallic", entry.metallic);
                material.SetColor("_EmissionColor", entry.emission * color.linear);
                material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
                if (entry.emission > 0f)
                    material.EnableKeyword("_EMISSION");
                else
                    material.DisableKeyword("_EMISSION");
                EditorUtility.SetDirty(material);
                materials.Add(entry.name, material);
            }
            AssetDatabase.SaveAssets();

            int meshes = 0;
            int vertices = 0;
            int triangles = 0;
            foreach (string file in Directory.GetFiles(ModelFolder, "*.fbx"))
            {
                string path = file.Replace('\\', '/');
                var importer = AssetImporter.GetAtPath(path) as ModelImporter;
                if (importer == null)
                    throw new InvalidOperationException($"找不到 FBX 导入器：{path}");
                importer.importAnimation = false;
                importer.importCameras = false;
                importer.importLights = false;
                importer.importBlendShapes = false;
                // 团结 2022.3.62t13 的烘入选项对这组 FBX 同时翻转 X、Z。
                importer.bakeAxisConversion = false;
                importer.preserveHierarchy = true;
                importer.importNormals = ModelImporterNormals.Import;
                importer.importTangents = ModelImporterTangents.CalculateMikk;
                importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;

                GameObject before = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                var used = new HashSet<Material>();
                foreach (Renderer renderer in before.GetComponentsInChildren<Renderer>())
                    used.UnionWith(renderer.sharedMaterials);
                foreach (Material original in used)
                {
                    if (original == null || !materials.TryGetValue(original.name, out Material material))
                        throw new InvalidDataException($"模型的材质没有色板条目：{path} / {original?.name}");
                    importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), original.name), material);
                }
                importer.SaveAndReimport();

                GameObject after = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                foreach (MeshFilter filter in after.GetComponentsInChildren<MeshFilter>())
                {
                    Mesh mesh = filter.sharedMesh;
                    if (mesh == null || !mesh.HasVertexAttribute(VertexAttribute.TexCoord0))
                        throw new InvalidDataException($"网格缺少 UV0：{path} / {filter.name}");
                    ++meshes;
                    vertices += mesh.vertexCount;
                    for (int subMesh = 0; subMesh < mesh.subMeshCount; ++subMesh)
                        triangles += (int)mesh.GetIndexCount(subMesh) / 3;
                }
                foreach (Renderer renderer in after.GetComponentsInChildren<Renderer>())
                foreach (Material material in renderer.sharedMaterials)
                {
                    if (material == null || !AssetDatabase.GetAssetPath(material).StartsWith(materialFolder + "/", StringComparison.Ordinal))
                        throw new InvalidDataException($"模型未关联外部团结材质：{path} / {renderer.name}");
                }
            }
            Debug.Log($"紫白机器人渲染资源：{meshes} 个网格、{vertices} 个顶点、{triangles} 个三角面。色板映射和 UV0 检查通过。");
        }
    }
}
