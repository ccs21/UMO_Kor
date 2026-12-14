using System;
using System.Collections;
using System.IO;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;

// Checks the latest GitHub release when the game starts and offers to update.
// Android (regular and gamepad edition): downloads the matching APK and opens the
// system installer; saves are kept because the package name and signature match.
// Windows: hands over to the PC build assistant, which pulls the new source and
// rebuilds the game, then starts it again.
public class UMOAutoUpdater : MonoBehaviour
{
#if (UNITY_ANDROID || UNITY_STANDALONE_WIN) && !UNITY_EDITOR
    private const string SkipKey = "UMOAutoUpdater.SkipTag";
    private const string PadPackage = "com.ccs21.umokor.pad";
    private const float ShowDeadlineSeconds = 90f;
    public const string AssistantPointerFile = "UMO_PC_Build_Assistant.path";

    private enum State { Hidden, Offer, Downloading, Verifying, ReadyToInstall, NeedsPermission, Message }

    private State state = State.Hidden;
    private string latestTag, latestVersion, releasePage, assetUrl, assetSha256, apkPath;
    private long assetSize;
    private string message;
    private float progress;
    private bool cancelDownload;
    private volatile int verifyResult; // 0 running, 1 ok, -1 bad
    private GameObject blocker;
    private GUIStyle boxStyle, textStyle, buttonStyle;
    private Font font;
    private int oldSleepTimeout;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Initialize()
    {
        var host = new GameObject("UMO Auto Updater");
        DontDestroyOnLoad(host);
        host.AddComponent<UMOAutoUpdater>();
    }

    private IEnumerator Start()
    {
        CleanupOldDownloads(null);
        using (UnityWebRequest request = UnityWebRequest.Get(UMOKoreanVersion.LatestReleaseApi))
        {
            request.timeout = 15;
            request.SetRequestHeader("Accept", "application/vnd.github+json");
            request.SetRequestHeader("User-Agent", "UMO-Kor-Updater");
            yield return request.SendWebRequest();
            if (request.isNetworkError || request.isHttpError)
            {
                Debug.Log("[UMOAutoUpdater] Release check skipped: " + request.error);
                yield break;
            }
            if (!ParseRelease(request.downloadHandler.text))
                yield break;
        }
        if (!IsNewer(latestVersion, UMOKoreanVersion.Current))
        {
            Debug.Log("[UMOAutoUpdater] Up to date: " + UMOKoreanVersion.Current + " (latest " + latestTag + ")");
            yield break;
        }
        if (PlayerPrefs.GetString(SkipKey, "") == latestTag)
            yield break;
        if (Time.realtimeSinceStartup > ShowDeadlineSeconds)
            yield break; // never interrupt play; ask again on the next launch
        Show(State.Offer);
    }

    private bool ParseRelease(string json)
    {
        Match tag = Regex.Match(json ?? "", "\"tag_name\"\\s*:\\s*\"([^\"]+)\"");
        if (!tag.Success)
            return false;
        latestTag = tag.Groups[1].Value;
        latestVersion = latestTag.TrimStart('v', 'V');
        releasePage = "https://github.com/" + UMOKoreanVersion.Repository + "/releases/tag/" + Uri.EscapeDataString(latestTag);
#if UNITY_ANDROID
        bool pad = Application.identifier == PadPackage;
        Regex wanted = new Regex(pad ? "^UMO_Kor_Pad-.+\\.apk$" : "^UMO_Kor-.+\\.apk$", RegexOptions.IgnoreCase);
        // Asset objects list "size" (and "digest" on newer GitHub) before "browser_download_url" with no nested object between.
        foreach (Match asset in Regex.Matches(json, "\"size\"\\s*:\\s*(\\d+)([^{}]*?)\"browser_download_url\"\\s*:\\s*\"([^\"]+)\""))
        {
            string url = asset.Groups[3].Value;
            string name = Uri.UnescapeDataString(url.Substring(url.LastIndexOf('/') + 1));
            if (!wanted.IsMatch(name))
                continue;
            assetUrl = url;
            long.TryParse(asset.Groups[1].Value, out assetSize);
            Match digest = Regex.Match(asset.Groups[2].Value, "\"digest\"\\s*:\\s*\"sha256:([0-9a-fA-F]{64})\"");
            assetSha256 = digest.Success ? digest.Groups[1].Value.ToLowerInvariant() : null;
            apkPath = Path.Combine(UpdateFolder(), name);
            break;
        }
#endif
        return true;
    }

    // Compares "1.2.3" style versions. A version with a suffix (1.0.0-beta.1) is older than the plain one.
    public static bool IsNewer(string candidate, string current)
    {
        // Pre-1.0.0 tags (1.1.17-ko-beta.N) used the game version as the number; they are always older.
        if ((candidate ?? "").IndexOf("-ko-", StringComparison.OrdinalIgnoreCase) >= 0)
            return false;
        Match a = Regex.Match(candidate ?? "", "^(\\d+)\\.(\\d+)\\.(\\d+)(.*)$");
        Match b = Regex.Match(current ?? "", "^(\\d+)\\.(\\d+)\\.(\\d+)(.*)$");
        if (!a.Success || !b.Success)
            return false;
        for (int i = 1; i <= 3; i++)
        {
            int x = int.Parse(a.Groups[i].Value), y = int.Parse(b.Groups[i].Value);
            if (x != y)
                return x > y;
        }
        string sa = a.Groups[4].Value, sb = b.Groups[4].Value;
        if (sa == sb)
            return false;
        if (sa.Length == 0)
            return true;
        if (sb.Length == 0)
            return false;
        return string.CompareOrdinal(sa, sb) > 0;
    }

    private void Show(State next)
    {
        state = next;
        if (next == State.Hidden)
        {
            if (blocker != null)
                Destroy(blocker);
            blocker = null;
            return;
        }
        if (blocker == null)
        {
            // A top-most canvas that swallows taps so the game behind the dialog does not react.
            blocker = new GameObject("UMO Auto Updater Blocker");
            DontDestroyOnLoad(blocker);
            Canvas canvas = blocker.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = short.MaxValue;
            blocker.AddComponent<GraphicRaycaster>();
            Image image = blocker.AddComponent<Image>();
            image.color = new Color(0f, 0f, 0f, 0.55f);
            image.raycastTarget = true;
        }
    }

    private string Mb(long bytes) { return (bytes / 1048576f).ToString("0") + "MB"; }

    private void OnGUI()
    {
        if (state == State.Hidden)
            return;
        EnsureStyles();
        float scale = Mathf.Min(Screen.width / 1280f, Screen.height / 720f);
        GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(scale, scale, 1f));
        float w = Screen.width / scale, h = Screen.height / scale;
        Rect box = new Rect((w - 820f) / 2f, (h - 420f) / 2f, 820f, 420f);
        GUI.Box(box, GUIContent.none, boxStyle);
        GUI.Box(box, GUIContent.none, boxStyle);
        Rect text = new Rect(box.x + 40f, box.y + 30f, box.width - 80f, 260f);
        Rect b1 = new Rect(box.x + 40f, box.yMax - 100f, 230f, 70f);
        Rect b2 = new Rect(box.x + 295f, box.yMax - 100f, 230f, 70f);
        Rect b3 = new Rect(box.x + 550f, box.yMax - 100f, 230f, 70f);
        string current = UMOKoreanVersion.Current;

        switch (state)
        {
            case State.Offer:
#if UNITY_ANDROID
                if (string.IsNullOrEmpty(assetUrl))
                {
                    GUI.Label(text, "새 버전 " + latestTag + "이(가) 나왔습니다. (현재 " + current + ")\n\n이 기기용 설치 파일을 릴리스에서 찾지 못했습니다.\n릴리스 페이지에서 직접 받아 주세요.", textStyle);
                    if (GUI.Button(b1, "릴리스 열기", buttonStyle)) { Application.OpenURL(releasePage); Show(State.Hidden); }
                }
                else
                {
                    GUI.Label(text, "새 버전 " + latestTag + "이(가) 나왔습니다. (현재 " + current + ")\n\n" + Mb(assetSize) + "를 내려받은 뒤 설치 화면이 열립니다.\n덮어 설치되므로 세이브와 게임 데이터는 그대로 유지됩니다.\nWi-Fi 연결을 권장합니다.", textStyle);
                    if (GUI.Button(b1, "지금 업데이트", buttonStyle)) StartCoroutine(Download());
                }
#else
                GUI.Label(text, "새 버전 " + latestTag + "이(가) 나왔습니다. (현재 " + current + ")\n\n[지금 업데이트]를 누르면 게임이 종료되고 PC 빌드 도우미가\n새 소스를 받아 다시 빌드한 뒤 게임을 다시 실행합니다.\n세이브와 게임 데이터는 그대로 유지됩니다.", textStyle);
                if (GUI.Button(b1, "지금 업데이트", buttonStyle)) StartPcUpdate();
#endif
                if (GUI.Button(b2, "나중에", buttonStyle)) Show(State.Hidden);
                if (GUI.Button(b3, "이 버전 건너뛰기", buttonStyle)) { PlayerPrefs.SetString(SkipKey, latestTag); PlayerPrefs.Save(); Show(State.Hidden); }
                break;
            case State.Downloading:
                GUI.Label(text, latestTag + " 내려받는 중... " + (progress * 100f).ToString("0") + "%\n" + Mb((long)(assetSize * progress)) + " / " + Mb(assetSize) + "\n\n화면을 끄거나 앱을 닫지 마세요.", textStyle);
                Rect bar = new Rect(text.x, text.y + 200f, text.width, 26f);
                GUI.Box(bar, GUIContent.none, boxStyle);
                GUI.Box(new Rect(bar.x, bar.y, bar.width * progress, bar.height), GUIContent.none, buttonStyle);
                if (GUI.Button(b3, "취소", buttonStyle)) cancelDownload = true;
                break;
            case State.Verifying:
                GUI.Label(text, "내려받은 파일을 확인하는 중입니다...", textStyle);
                break;
            case State.ReadyToInstall:
                GUI.Label(text, "다운로드가 끝났습니다.\n\n[설치]를 누르고 설치 화면에서 '업데이트'를 눌러 주세요.\n설치가 끝나면 앱을 다시 실행하면 됩니다.", textStyle);
                if (GUI.Button(b1, "설치", buttonStyle)) Install();
                if (GUI.Button(b3, "나중에", buttonStyle)) Show(State.Hidden);
                break;
            case State.NeedsPermission:
                GUI.Label(text, "처음 한 번만 설정이 필요합니다.\n\n열린 설정 화면에서 '이 출처 허용'(알 수 없는 앱 설치)을 켠 뒤\n게임으로 돌아와 [설치]를 눌러 주세요.", textStyle);
                if (GUI.Button(b1, "설치", buttonStyle)) Install();
                if (GUI.Button(b2, "설정 다시 열기", buttonStyle)) OpenInstallSettings();
                if (GUI.Button(b3, "나중에", buttonStyle)) Show(State.Hidden);
                break;
            case State.Message:
                GUI.Label(text, message, textStyle);
                if (GUI.Button(b1, "릴리스 열기", buttonStyle)) { Application.OpenURL(releasePage ?? UMOKoreanVersion.ReleasesPage); Show(State.Hidden); }
                if (GUI.Button(b3, "닫기", buttonStyle)) Show(State.Hidden);
                break;
        }
        GUI.matrix = Matrix4x4.identity;
    }

    private void EnsureStyles()
    {
        if (boxStyle != null)
            return;
        font = PickKoreanFont();
        var dark = new Texture2D(1, 1); dark.SetPixel(0, 0, new Color(0.1f, 0.12f, 0.18f, 0.97f)); dark.Apply();
        var blue = new Texture2D(1, 1); blue.SetPixel(0, 0, new Color(0.18f, 0.42f, 0.72f, 1f)); blue.Apply();
        var blueHover = new Texture2D(1, 1); blueHover.SetPixel(0, 0, new Color(0.26f, 0.52f, 0.84f, 1f)); blueHover.Apply();
        boxStyle = new GUIStyle(GUI.skin.box); boxStyle.normal.background = dark;
        textStyle = new GUIStyle(GUI.skin.label) { fontSize = 30, wordWrap = true, alignment = TextAnchor.UpperLeft };
        textStyle.normal.textColor = Color.white;
        buttonStyle = new GUIStyle(GUI.skin.button) { fontSize = 28, alignment = TextAnchor.MiddleCenter };
        buttonStyle.normal.background = blue; buttonStyle.hover.background = blueHover; buttonStyle.active.background = blueHover;
        buttonStyle.normal.textColor = buttonStyle.hover.textColor = buttonStyle.active.textColor = Color.white;
        if (font != null)
        {
            textStyle.font = font;
            buttonStyle.font = font;
        }
    }

    private static Font PickKoreanFont()
    {
        try
        {
            string[] installed = Font.GetOSInstalledFontNames();
            string[] preferred = { "Malgun Gothic", "맑은 고딕", "Noto Sans CJK KR", "NotoSansCJK", "Noto Sans KR", "NanumGothic", "SamsungKorean", "SEC CJK", "Droid Sans Fallback", "DroidSansFallback" };
            foreach (string want in preferred)
                foreach (string name in installed)
                    if (name.IndexOf(want, StringComparison.OrdinalIgnoreCase) >= 0)
                        return Font.CreateDynamicFontFromOSFont(name, 30);
            foreach (string name in installed)
                if (name.IndexOf("CJK", StringComparison.OrdinalIgnoreCase) >= 0 || name.IndexOf("KR", StringComparison.Ordinal) >= 0)
                    return Font.CreateDynamicFontFromOSFont(name, 30);
        }
        catch (Exception e)
        {
            Debug.Log("[UMOAutoUpdater] Font lookup failed: " + e.Message);
        }
        return null; // Unity's default font still falls back to OS fonts on most devices.
    }

    private static string UpdateFolder()
    {
        return Path.Combine(Application.temporaryCachePath, "update");
    }

    private void CleanupOldDownloads(string keep)
    {
        try
        {
            string folder = UpdateFolder();
            if (!Directory.Exists(folder))
                return;
            foreach (string file in Directory.GetFiles(folder))
                if (keep == null || !string.Equals(file, keep, StringComparison.OrdinalIgnoreCase))
                    File.Delete(file);
        }
        catch (Exception e)
        {
            Debug.Log("[UMOAutoUpdater] Cleanup failed: " + e.Message);
        }
    }

    private IEnumerator Download()
    {
        Directory.CreateDirectory(UpdateFolder());
        CleanupOldDownloads(apkPath);
        if (File.Exists(apkPath) && new FileInfo(apkPath).Length == assetSize)
        {
            yield return Verify();
            yield break;
        }
        string partial = apkPath + ".part";
        cancelDownload = false;
        progress = 0f;
        oldSleepTimeout = Screen.sleepTimeout;
        Screen.sleepTimeout = SleepTimeout.NeverSleep;
        Show(State.Downloading);
        using (UnityWebRequest request = new UnityWebRequest(assetUrl, UnityWebRequest.kHttpVerbGET))
        {
            request.downloadHandler = new DownloadHandlerFile(partial) { removeFileOnAbort = true };
            request.SetRequestHeader("User-Agent", "UMO-Kor-Updater");
            request.SendWebRequest();
            while (!request.isDone)
            {
                if (cancelDownload)
                {
                    request.Abort();
                    break;
                }
                progress = request.downloadProgress;
                yield return null;
            }
            Screen.sleepTimeout = oldSleepTimeout;
            if (cancelDownload)
            {
                TryDelete(partial);
                Show(State.Hidden);
                yield break;
            }
            if (request.isNetworkError || request.isHttpError)
            {
                TryDelete(partial);
                Fail("다운로드에 실패했습니다: " + request.error + "\n\n네트워크와 저장 공간(" + Mb(assetSize * 2) + " 이상 권장)을 확인하거나\n릴리스 페이지에서 직접 받아 설치해 주세요.");
                yield break;
            }
        }
        try
        {
            if (File.Exists(apkPath))
                File.Delete(apkPath);
            File.Move(partial, apkPath);
        }
        catch (Exception e)
        {
            Fail("내려받은 파일을 저장하지 못했습니다: " + e.Message);
            yield break;
        }
        yield return Verify();
    }

    private IEnumerator Verify()
    {
        Show(State.Verifying);
        long length = File.Exists(apkPath) ? new FileInfo(apkPath).Length : -1;
        if (assetSize > 0 && length != assetSize)
        {
            TryDelete(apkPath);
            Fail("내려받은 파일 크기가 맞지 않습니다. 다시 시도해 주세요.");
            yield break;
        }
        if (!string.IsNullOrEmpty(assetSha256))
        {
            verifyResult = 0;
            string path = apkPath, expected = assetSha256;
            new Thread(() =>
            {
                try
                {
                    using (var sha = SHA256.Create())
                    using (var input = File.OpenRead(path))
                        verifyResult = BitConverter.ToString(sha.ComputeHash(input)).Replace("-", "").ToLowerInvariant() == expected ? 1 : -1;
                }
                catch { verifyResult = -1; }
            }) { IsBackground = true }.Start();
            while (verifyResult == 0)
                yield return null;
            if (verifyResult < 0)
            {
                TryDelete(apkPath);
                Fail("내려받은 파일이 손상되었습니다. 다시 시도해 주세요.");
                yield break;
            }
        }
        Show(State.ReadyToInstall);
        Install();
    }

    private void Install()
    {
#if UNITY_ANDROID
        try
        {
            string result = AndroidInstaller.Install(apkPath);
            Show(result == AndroidInstaller.NeedsPermission ? State.NeedsPermission : State.ReadyToInstall);
        }
        catch (Exception e)
        {
            Fail("설치 화면을 열지 못했습니다: " + e.Message + "\n\n내려받은 파일: " + apkPath);
        }
#endif
    }

    private void OpenInstallSettings()
    {
#if UNITY_ANDROID
        try
        {
            AndroidInstaller.OpenInstallPermissionSettings();
        }
        catch (Exception e)
        {
            Fail("설정 화면을 열지 못했습니다: " + e.Message);
        }
#endif
    }

    private void OnApplicationFocus(bool focused)
    {
        // Coming back from the "install unknown apps" switch: continue automatically.
        if (focused && state == State.NeedsPermission)
        {
#if UNITY_ANDROID
            try
            {
                if (AndroidInstaller.CanInstall())
                    Install();
            }
            catch (Exception e)
            {
                Debug.Log("[UMOAutoUpdater] Permission check failed: " + e.Message);
            }
#endif
        }
    }

#if UNITY_ANDROID
    // Opens the Android package installer for the downloaded APK. Written with JNI calls
    // from C# instead of a Java plugin class: Unity did not compile the .java source into
    // 1.0.0/1.0.1, which caused ClassNotFoundException. Android never allows a silent
    // install; the user confirms it, and on Android 8+ allows "install unknown apps" once.
    private static class AndroidInstaller
    {
        public const string Started = "started";
        public const string NeedsPermission = "permission";
        private const int FlagActivityNewTask = 0x10000000;
        private const int FlagGrantReadUriPermission = 0x00000001;

        private static AndroidJavaObject CurrentActivity()
        {
            using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                return player.GetStatic<AndroidJavaObject>("currentActivity");
        }

        private static int SdkInt()
        {
            using (var version = new AndroidJavaClass("android.os.Build$VERSION"))
                return version.GetStatic<int>("SDK_INT");
        }

        public static bool CanInstall()
        {
            if (SdkInt() < 26)
                return true;
            using (var activity = CurrentActivity())
            using (var pm = activity.Call<AndroidJavaObject>("getPackageManager"))
                return pm.Call<bool>("canRequestPackageInstalls");
        }

        public static void OpenInstallPermissionSettings()
        {
            if (SdkInt() < 26)
                return;
            using (var activity = CurrentActivity())
            using (var uriClass = new AndroidJavaClass("android.net.Uri"))
            using (var uri = uriClass.CallStatic<AndroidJavaObject>("parse", "package:" + activity.Call<string>("getPackageName")))
            using (var intent = new AndroidJavaObject("android.content.Intent", "android.settings.MANAGE_UNKNOWN_APP_SOURCES", uri))
            {
                intent.Call<AndroidJavaObject>("addFlags", FlagActivityNewTask).Dispose();
                activity.Call("startActivity", intent);
            }
        }

        public static string Install(string path)
        {
            if (!CanInstall())
            {
                OpenInstallPermissionSettings();
                return NeedsPermission;
            }
            if (!File.Exists(path))
                throw new InvalidOperationException("Update file is missing: " + path);
            using (var activity = CurrentActivity())
            using (var file = new AndroidJavaObject("java.io.File", path))
            {
                string package = activity.Call<string>("getPackageName");
                AndroidJavaObject intent;
                if (SdkInt() >= 24)
                {
                    using (var provider = new AndroidJavaClass("androidx.core.content.FileProvider"))
                    using (var uri = provider.CallStatic<AndroidJavaObject>("getUriForFile", activity, package + ".fileprovider", file))
                    {
                        intent = new AndroidJavaObject("android.content.Intent", "android.intent.action.INSTALL_PACKAGE");
                        intent.Call<AndroidJavaObject>("setData", uri).Dispose();
                        intent.Call<AndroidJavaObject>("addFlags", FlagGrantReadUriPermission).Dispose();
                    }
                }
                else
                {
                    file.Call<bool>("setReadable", true, false);
                    using (var uriClass = new AndroidJavaClass("android.net.Uri"))
                    using (var uri = uriClass.CallStatic<AndroidJavaObject>("fromFile", file))
                    {
                        intent = new AndroidJavaObject("android.content.Intent", "android.intent.action.VIEW");
                        intent.Call<AndroidJavaObject>("setDataAndType", uri, "application/vnd.android.package-archive").Dispose();
                    }
                }
                using (intent)
                {
                    intent.Call<AndroidJavaObject>("putExtra", "android.intent.extra.NOT_UNKNOWN_SOURCE", true).Dispose();
                    intent.Call<AndroidJavaObject>("putExtra", "android.intent.extra.INSTALLER_PACKAGE_NAME", package).Dispose();
                    intent.Call<AndroidJavaObject>("addFlags", FlagActivityNewTask).Dispose();
                    activity.Call("startActivity", intent);
                }
            }
            return Started;
        }
    }
#endif

    private void StartPcUpdate()
    {
        // The PC build assistant writes its own path next to the game after a successful build.
        string assistant = null;
        try
        {
            string gameRoot = Path.GetDirectoryName(Application.dataPath);
            string pointer = Path.Combine(gameRoot, AssistantPointerFile);
            if (File.Exists(pointer))
                assistant = File.ReadAllText(pointer).Trim();
            if (string.IsNullOrEmpty(assistant) || !File.Exists(assistant))
            {
                // Default layout: <workspace>\UMO_Kor\Unity\Build\Windows\UMO_Kor\UMO_Kor.exe
                DirectoryInfo dir = new DirectoryInfo(gameRoot);
                for (int i = 0; i < 5 && dir != null; i++)
                    dir = dir.Parent;
                string guess = dir == null ? null : Path.Combine(dir.FullName, "UMO_PC_Build_Assistant.exe");
                assistant = guess != null && File.Exists(guess) ? guess : null;
            }
            if (assistant == null)
            {
                Fail("PC 빌드 도우미(UMO_PC_Build_Assistant.exe)를 찾지 못했습니다.\n\n도우미를 직접 실행해 [업데이트 확인]을 누르거나,\n릴리스 페이지에서 새 도우미를 받아 주세요.");
                return;
            }
            // <workspace>\UMO_Kor\Unity\Build\Windows\UMO_Kor -> <workspace>
            DirectoryInfo workspace = new DirectoryInfo(gameRoot);
            for (int i = 0; i < 5 && workspace != null; i++)
                workspace = workspace.Parent;
            string arguments = "--update" + (workspace == null ? "" : " --workspace \"" + workspace.FullName.TrimEnd('\\') + "\"");
            var start = new System.Diagnostics.ProcessStartInfo(assistant, arguments)
            {
                WorkingDirectory = Path.GetDirectoryName(assistant),
                UseShellExecute = true
            };
            System.Diagnostics.Process.Start(start);
            Application.Quit();
        }
        catch (Exception e)
        {
            Fail("PC 빌드 도우미를 실행하지 못했습니다: " + e.Message);
        }
    }

    private void Fail(string text)
    {
        Screen.sleepTimeout = oldSleepTimeout == 0 ? SleepTimeout.SystemSetting : oldSleepTimeout;
        message = text;
        Show(State.Message);
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { }
    }
#endif
}
