using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace HealthChoices.EditorTools
{
    /// <summary>Logs the size of every Kenney model (used to lay out the rendered backgrounds).</summary>
    public static class ModelProbe
    {
        public static void Run()
        {
            var sb = new System.Text.StringBuilder();
            foreach (var path in Directory.GetFiles("Assets/ThirdParty/Kenney", "*.fbx", SearchOption.AllDirectories).OrderBy(p => p))
            {
                var go = AssetDatabase.LoadAssetAtPath<GameObject>(path.Replace('\\', '/'));
                if (!go) { sb.AppendLine("MISSING " + path); continue; }
                var rs = go.GetComponentsInChildren<Renderer>();
                if (rs.Length == 0) continue;
                var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
                var mats = string.Join(",", rs.SelectMany(r => r.sharedMaterials).Where(m => m).Select(m => m.name + (m.mainTexture ? "*" : "")).Distinct());
                sb.AppendLine($"{path.Substring(25)}  size={b.size.x:0.00}x{b.size.y:0.00}x{b.size.z:0.00} center={b.center.x:0.00},{b.center.y:0.00},{b.center.z:0.00} mats={mats}");
            }
            File.WriteAllText(Path.Combine(Application.dataPath, "../Temp/models.txt"), sb.ToString());
        }
    }
}
