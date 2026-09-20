#if UNITY_EDITOR
using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class OneJourneyReleaseBuilder
{
    public const string ReleaseVersion = "0.1.0";
    public const string CompanyName = "OneJourney";
    public const string ProductName = "一人旅途";
    public const string ApplicationIdentifier = "com.onejourney.game";
    public const string ExecutableName = "OneJourney.exe";

    private const string ReleaseConfigPath = "Assets/Data/Resources/Configs/GameConfig_Release.asset";
    private const string IconPath = "Assets/Art/Branding/OneJourneyIcon.png";
    private const string TmpFallbackFontAssetPath = "Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF - Fallback.asset";
    private const string RelativeOutputDirectory = "Builds/Windows/OneJourney_0.1.0_Windows_x64";

    [MenuItem("Build/One Journey/Configure Release Settings")]
    public static void ConfigureReleaseSettings()
    {
        ConfigurePlayerSettings();
        ValidateReleaseConfig();
        AssetDatabase.SaveAssets();
        Debug.Log("[ReleaseBuild] Windows Release 设置已配置。版本：" + ReleaseVersion);
    }

    [MenuItem("Build/One Journey/Build Windows Release")]
    public static void BuildWindowsRelease()
    {
        ConfigurePlayerSettings();
        ValidateReleaseConfig();

        if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.StandaloneWindows64)
        {
            if (!EditorUserBuildSettings.SwitchActiveBuildTarget(
                    BuildTargetGroup.Standalone, BuildTarget.StandaloneWindows64))
            {
                throw new InvalidOperationException("无法切换到 StandaloneWindows64 构建目标。");
            }
        }

        EditorUserBuildSettings.selectedStandaloneTarget = BuildTarget.StandaloneWindows64;
        EditorUserBuildSettings.development = false;
        EditorUserBuildSettings.connectProfiler = false;
        EditorUserBuildSettings.allowDebugging = false;

        string[] scenes = EditorBuildSettings.scenes
            .Where(scene => scene.enabled && !string.IsNullOrWhiteSpace(scene.path))
            .Select(scene => scene.path)
            .ToArray();
        if (scenes.Length == 0)
        {
            throw new InvalidOperationException("Build Settings 中没有启用的场景。");
        }

        string outputDirectory = GetOutputDirectory();
        if (Directory.Exists(outputDirectory))
        {
            Directory.Delete(outputDirectory, true);
        }
        Directory.CreateDirectory(outputDirectory);

        var options = new BuildPlayerOptions
        {
            scenes = scenes,
            locationPathName = Path.Combine(outputDirectory, ExecutableName),
            target = BuildTarget.StandaloneWindows64,
            options = BuildOptions.StrictMode | BuildOptions.CompressWithLz4HC
        };

        byte[] fallbackFontSnapshot = SnapshotAssetFile(TmpFallbackFontAssetPath);
        BuildReport report = null;
        string archivePath = null;
        try
        {
            report = BuildPipeline.BuildPlayer(options);
            if (report.summary.result != BuildResult.Succeeded)
            {
                throw new InvalidOperationException(
                    "Windows Release 构建失败：" + report.summary.result
                    + "，错误 " + report.summary.totalErrors
                    + "，警告 " + report.summary.totalWarnings);
            }

            WriteDistributionFiles(outputDirectory, report);
            archivePath = CreateDistributionArchive(outputDirectory);
        }
        finally
        {
            // Unity/TMP 构建流程会临时清空动态 fallback atlas；无论构建结果如何都恢复源资产。
            RestoreAssetFile(TmpFallbackFontAssetPath, fallbackFontSnapshot);
        }

        Debug.Log(
            "[ReleaseBuild] 构建成功：" + outputDirectory
            + "，大小 " + FormatBytes(report.summary.totalSize)
            + "，耗时 " + report.summary.totalTime
            + "，上传包 " + archivePath);

        if (!Application.isBatchMode)
        {
            EditorUtility.RevealInFinder(outputDirectory);
        }
    }

    [MenuItem("Build/One Journey/Package Existing Windows Release")]
    public static void PackageExistingWindowsRelease()
    {
        string outputDirectory = GetOutputDirectory();
        if (!File.Exists(Path.Combine(outputDirectory, ExecutableName)))
        {
            throw new InvalidOperationException("没有可封包的 Windows Release：" + outputDirectory);
        }

        string archivePath = CreateDistributionArchive(outputDirectory);
        Debug.Log("[ReleaseBuild] itch.io 上传包已生成：" + archivePath);
        if (!Application.isBatchMode)
        {
            EditorUtility.RevealInFinder(archivePath);
        }
    }

    public static string GetOutputDirectory()
    {
        string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        return Path.Combine(projectRoot, RelativeOutputDirectory.Replace('/', Path.DirectorySeparatorChar));
    }

    private static byte[] SnapshotAssetFile(string assetPath)
    {
        string absolutePath = AssetPathToAbsolute(assetPath);
        return File.Exists(absolutePath) ? File.ReadAllBytes(absolutePath) : null;
    }

    private static void RestoreAssetFile(string assetPath, byte[] snapshot)
    {
        if (snapshot == null) return;

        string absolutePath = AssetPathToAbsolute(assetPath);
        byte[] current = File.Exists(absolutePath) ? File.ReadAllBytes(absolutePath) : null;
        if (current != null && current.SequenceEqual(snapshot)) return;

        File.WriteAllBytes(absolutePath, snapshot);
        AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
    }

    private static string AssetPathToAbsolute(string assetPath)
    {
        string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        return Path.Combine(projectRoot, assetPath.Replace('/', Path.DirectorySeparatorChar));
    }

    private static void ConfigurePlayerSettings()
    {
        PlayerSettings.companyName = CompanyName;
        PlayerSettings.productName = ProductName;
        PlayerSettings.bundleVersion = ReleaseVersion;
        PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.Standalone, ApplicationIdentifier);

        PlayerSettings.defaultScreenWidth = 1920;
        PlayerSettings.defaultScreenHeight = 1080;
        PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow;
        PlayerSettings.resizableWindow = true;
        PlayerSettings.allowFullscreenSwitch = true;
        PlayerSettings.runInBackground = false;
        PlayerSettings.visibleInBackground = false;
        PlayerSettings.forceSingleInstance = true;
        PlayerSettings.usePlayerLog = true;

        PlayerSettings.SetScriptingBackend(BuildTargetGroup.Standalone, ScriptingImplementation.Mono2x);
        PlayerSettings.SetApiCompatibilityLevel(BuildTargetGroup.Standalone, ApiCompatibilityLevel.NET_Standard_2_0);
        PlayerSettings.SetManagedStrippingLevel(BuildTargetGroup.Standalone, ManagedStrippingLevel.Disabled);

        Texture2D icon = AssetDatabase.LoadAssetAtPath<Texture2D>(IconPath);
        if (icon == null)
        {
            throw new InvalidOperationException("缺少发布图标：" + IconPath);
        }

        int iconCount = PlayerSettings.GetIconSizes(NamedBuildTarget.Standalone, IconKind.Application).Length;
        PlayerSettings.SetIcons(
            NamedBuildTarget.Standalone,
            Enumerable.Repeat(icon, iconCount).ToArray(),
            IconKind.Application);
    }

    private static void ValidateReleaseConfig()
    {
        ScriptableObject config = AssetDatabase.LoadAssetAtPath<ScriptableObject>(ReleaseConfigPath);
        if (config == null)
        {
            throw new InvalidOperationException("缺少 Release 配置资产：" + ReleaseConfigPath);
        }

        var serialized = new SerializedObject(config);
        SerializedProperty mode = serialized.FindProperty("_mode");
        SerializedProperty showHud = serialized.FindProperty("_showTestHud");
        SerializedProperty enableTests = serialized.FindProperty("_enableTestEntries");
        if (mode == null || showHud == null || enableTests == null
            || mode.enumValueIndex != 2 || showHud.boolValue || enableTests.boolValue)
        {
            throw new InvalidOperationException("Release 配置必须为 Release 模式，并关闭 TestHud 与测试入口。");
        }
    }

    private static void WriteDistributionFiles(string outputDirectory, BuildReport report)
    {
        string readme =
            "一人旅途 / One Journey\r\n"
            + "Version " + ReleaseVersion + " MVP\r\n"
            + "Windows x64\r\n\r\n"
            + "启动方式\r\n"
            + "双击 OneJourney.exe。首次启动后可选择“新游戏”，之后可通过“继续游戏”读取自动存档。\r\n\r\n"
            + "操作\r\n"
            + "鼠标：点击按钮、卡牌、目标和地图节点。\r\n"
            + "键盘：方向键或 Tab/Shift+Tab 切换焦点，Enter/Space 确认，Esc 返回或取消，H/F1 打开规则说明。\r\n"
            + "Alt+Enter：切换全屏窗口模式。\r\n\r\n"
            + "存档与日志\r\n"
            + "存档会在安全节点自动写入本地。遇到问题时，请附上以下目录中的 Player.log：\r\n"
            + "%USERPROFILE%\\AppData\\LocalLow\\OneJourney\\一人旅途\\\r\n";
        File.WriteAllText(Path.Combine(outputDirectory, "README.txt"), readme, new UTF8Encoding(true));

        string buildInfo =
            "Product=" + ProductName + Environment.NewLine
            + "Version=" + ReleaseVersion + Environment.NewLine
            + "Platform=Windows x64" + Environment.NewLine
            + "BuildTime=" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + Environment.NewLine
            + "Unity=" + Application.unityVersion + Environment.NewLine
            + "SizeBytes=" + report.summary.totalSize + Environment.NewLine;
        File.WriteAllText(Path.Combine(outputDirectory, "BUILD_INFO.txt"), buildInfo, Encoding.UTF8);
    }

    private static string CreateDistributionArchive(string outputDirectory)
    {
        string archivePath = outputDirectory + ".zip";
        string hashPath = outputDirectory + ".sha256.txt";
        if (File.Exists(archivePath)) File.Delete(archivePath);
        if (File.Exists(hashPath)) File.Delete(hashPath);

        ZipFile.CreateFromDirectory(
            outputDirectory,
            archivePath,
            System.IO.Compression.CompressionLevel.Optimal,
            false);

        using (var archive = ZipFile.OpenRead(archivePath))
        {
            string[] names = archive.Entries.Select(entry => entry.FullName.Replace('\\', '/')).ToArray();
            string[] required = { ExecutableName, "UnityPlayer.dll", "README.txt", "BUILD_INFO.txt" };
            foreach (string requiredFile in required)
            {
                if (!names.Contains(requiredFile))
                    throw new InvalidOperationException("上传包缺少文件：" + requiredFile);
            }

            if (names.Any(name => name.EndsWith("OneJourney.EditModeTests.dll", StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException("EditMode 测试程序集不应进入上传包。");
        }

        string hash;
        using (var sha = SHA256.Create())
        using (var stream = File.OpenRead(archivePath))
        {
            hash = BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", string.Empty).ToLowerInvariant();
        }
        File.WriteAllText(
            hashPath,
            hash + "  " + Path.GetFileName(archivePath) + Environment.NewLine,
            Encoding.ASCII);
        return archivePath;
    }

    private static string FormatBytes(ulong bytes)
    {
        string[] suffixes = { "B", "KB", "MB", "GB" };
        double value = bytes;
        int suffix = 0;
        while (value >= 1024d && suffix < suffixes.Length - 1)
        {
            value /= 1024d;
            suffix++;
        }
        return value.ToString("0.##") + " " + suffixes[suffix];
    }
}
#endif
