// Single source of truth for the Korean patch version.
// Release tags are "v" + Current (for example v1.0.0). The auto updater compares
// this value with the latest GitHub release, so bump it for every release.
public static class UMOKoreanVersion
{
    public const string Current = "1.0.2";

    // Original UMO game version this patch is based on. DLC compatibility checks
    // use this instead of Application.version, which now carries Current.
    public const string GameVersion = "1.1.17";

    public const string Repository = "ccs21/UMO_Kor";
    public const string LatestReleaseApi = "https://api.github.com/repos/" + Repository + "/releases/latest";
    public const string ReleasesPage = "https://github.com/" + Repository + "/releases/latest";
}
