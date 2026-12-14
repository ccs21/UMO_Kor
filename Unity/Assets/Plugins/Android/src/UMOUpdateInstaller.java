package com.ccs21.umokor.update;

import java.io.File;

import android.app.Activity;
import android.content.Intent;
import android.net.Uri;
import android.os.Build;
import android.provider.Settings;

import androidx.core.content.FileProvider;

/**
 * Opens the Android package installer for an APK downloaded by UMOAutoUpdater.
 * Android never allows a silent install for a normal app: the user confirms it,
 * and on Android 8+ the user must allow "install unknown apps" for this app once.
 */
public final class UMOUpdateInstaller {
    public static final String RESULT_STARTED = "started";
    public static final String RESULT_NEEDS_PERMISSION = "permission";

    private UMOUpdateInstaller() {
    }

    public static boolean canInstall(Activity activity) {
        if (Build.VERSION.SDK_INT < 26) {
            return true;
        }
        return activity.getPackageManager().canRequestPackageInstalls();
    }

    /** Opens the "install unknown apps" switch for this app (Android 8+). */
    public static void openInstallPermissionSettings(Activity activity) {
        if (Build.VERSION.SDK_INT < 26) {
            return;
        }
        Intent intent = new Intent(Settings.ACTION_MANAGE_UNKNOWN_APP_SOURCES,
                Uri.parse("package:" + activity.getPackageName()));
        intent.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK);
        activity.startActivity(intent);
    }

    /** Returns RESULT_STARTED, RESULT_NEEDS_PERMISSION, or throws on failure. */
    public static String install(Activity activity, String apkPath) {
        if (!canInstall(activity)) {
            openInstallPermissionSettings(activity);
            return RESULT_NEEDS_PERMISSION;
        }
        File apk = new File(apkPath);
        if (!apk.isFile()) {
            throw new IllegalStateException("Update file is missing: " + apkPath);
        }
        Intent intent;
        if (Build.VERSION.SDK_INT >= 24) {
            Uri uri = FileProvider.getUriForFile(activity, activity.getPackageName() + ".fileprovider", apk);
            intent = new Intent(Intent.ACTION_INSTALL_PACKAGE);
            intent.setData(uri);
            intent.addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION);
        } else {
            apk.setReadable(true, false);
            intent = new Intent(Intent.ACTION_VIEW);
            intent.setDataAndType(Uri.fromFile(apk), "application/vnd.android.package-archive");
        }
        intent.putExtra(Intent.EXTRA_NOT_UNKNOWN_SOURCE, true);
        intent.putExtra(Intent.EXTRA_INSTALLER_PACKAGE_NAME, activity.getPackageName());
        intent.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK);
        activity.startActivity(intent);
        return RESULT_STARTED;
    }
}
