using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

public class ExportCustomAvatarsAssetBundle
{
    private const string assetBundleName = "custom_avatars_assets";

    [MenuItem("Assets/Export Custom Avatars Asset Bundle", priority = 1100)]
    public static void BuildAssetBundle()
    {
        string resourcesPath = GetDefaultOutputPath();
        string targetPath = EditorUtility.SaveFilePanel("Export Custom Avatars Asset Bundle", Path.GetDirectoryName(resourcesPath), "Assets", string.Empty);

        if (string.IsNullOrEmpty(targetPath))
        {
            return;
        }

        if (!Build(targetPath))
        {
            EditorUtility.DisplayDialog("Failed to build asset bundle!", "Failed to build asset bundle! Check the console for details.", "OK");
            return;
        }

        EditorUtility.DisplayDialog("Export Successful!", "Asset bundle exported successfully!", "OK");
    }

    /// <summary>
    /// Batch mode entry point. Writes the bundle to Source/CustomAvatar/Resources/Assets, or to the path after -out.
    /// Unity.exe -batchmode -nographics -quit -projectPath Unity/CustomAvatar -executeMethod ExportCustomAvatarsAssetBundle.BuildBatch [-out path]
    /// </summary>
    public static void BuildBatch()
    {
        string[] args = System.Environment.GetCommandLineArgs();
        int outIndex = System.Array.IndexOf(args, "-out");
        string targetPath = outIndex >= 0 && outIndex + 1 < args.Length ? args[outIndex + 1] : GetDefaultOutputPath();

        if (!Build(targetPath))
        {
            EditorApplication.Exit(1);
        }
    }

    private static string GetDefaultOutputPath()
    {
        return Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "..", "Source", "CustomAvatar", "Resources", "Assets"));
    }

    private static bool Build(string targetPath)
    {
        // Beat Saber renders with single-pass instanced stereo; without it the STEREO_INSTANCING_ON variants are stripped
        XRSetup.EnsureSinglePassInstanced();

        // Assets labelled with the bundle name, plus every shader in Assets/Shaders: the mod's own shaders and the
        // Unity 6 builds of the avatar SDK shaders that get swapped onto avatar materials by name when an avatar loads.
        string[] shaders = AssetDatabase.FindAssets("t:Shader", new[] { "Assets/Shaders" }).Select(AssetDatabase.GUIDToAssetPath).ToArray();

        foreach (string shaderPath in shaders)
        {
            Shader shader = AssetDatabase.LoadAssetAtPath<Shader>(shaderPath);

            if (shader == null || ShaderUtil.ShaderHasError(shader))
            {
                Debug.LogError($"Shader '{shaderPath}' has compile errors; not building the asset bundle");
                return false;
            }
        }

        AssetBundleBuild assetBundleBuild = new()
        {
            assetBundleName = assetBundleName,
            assetNames = AssetDatabase.GetAssetPathsFromAssetBundle(assetBundleName).Union(shaders).Distinct().ToArray(),
        };

        Debug.Log($"Building '{assetBundleName}' with:\n{string.Join("\n", assetBundleBuild.assetNames)}");

        AssetBundleManifest manifest = BuildPipeline.BuildAssetBundles(Application.temporaryCachePath, new AssetBundleBuild[] { assetBundleBuild }, BuildAssetBundleOptions.ForceRebuildAssetBundle | BuildAssetBundleOptions.ChunkBasedCompression, BuildTarget.StandaloneWindows64);

        if (manifest == null)
        {
            Debug.LogError("Asset bundle build failed");
            return false;
        }

        string fileName = manifest.GetAllAssetBundles()[0];
        Directory.CreateDirectory(Path.GetDirectoryName(targetPath));
        File.Copy(Path.Combine(Application.temporaryCachePath, fileName), targetPath, true);
        Debug.Log($"Exported '{assetBundleName}' to '{targetPath}'");
        return true;
    }
}
