package jp.co.xeen.xeapp;

import android.content.Intent;
import android.media.AudioManager;
import android.net.Uri;
import android.os.Bundle;
import android.util.Log;
import android.view.InputDevice;
import android.view.KeyEvent;
import android.view.MotionEvent;

import java.io.BufferedInputStream;
import java.io.BufferedReader;
import java.io.ByteArrayOutputStream;
import java.io.IOException;
import java.io.InputStream;
import java.io.InputStreamReader;
import java.net.URI;
import java.util.Objects;

//import com.adjust.sdk.Adjust;
import com.unity3d.player.UnityPlayer;
import com.unity3d.player.UnityPlayerActivity;
//import jp.dena.sakasho.api.SakashoFacebookWithBrowser;
//import jp.dena.sakasho.api.SakashoLine;
//import jp.dena.sakasho.api.SakashoTwitter;

public class OverrideUnityPlayerNativeActivity extends UnityPlayerActivity {
    //private static final String CREATE_PLAYER_PATH = "/create_player";
    //private static final String FACEBOOK_CALLBACK = "facebook_callback";
    //private static final String LINE_CALLBACK = "line_callback";
    //private static final String LINK_WITH_PATH = "/linkage";
    //private static final String SCHEME_MAP = "uta-macross";
    //private static final String TWITTER_CALLBACK = "twitter_callback";
    private static volatile boolean active;
    private static int m_result;

    // UMO gamepad edition. Only the UMO_ANDROID_PAD build calls setPadCapture;
    // the regular Korean edition never enables it, so its input is unchanged.
    // The bit layout matches XInput so the C# lane mapping is shared with Windows.
    private static volatile boolean padCapture;
    private static final Object padLock = new Object();
    private static int padKeyButtons, padHatButtons, padKeyTriggers, padAxisLt, padAxisRt;

    public static void setPadCapture(boolean enabled) {
        padCapture = enabled;
        if (!enabled) clearPadState();
    }

    // Low 16 bits: XInput button mask. Bits 16-23: LT, bits 24-31: RT (0-255).
    public static int getPadState() {
        synchronized (padLock) {
            int buttons = padKeyButtons | padHatButtons;
            int lt = Math.max(padAxisLt, (padKeyTriggers & 1) != 0 ? 255 : 0);
            int rt = Math.max(padAxisRt, (padKeyTriggers & 2) != 0 ? 255 : 0);
            return (buttons & 0xFFFF) | (lt << 16) | (rt << 24);
        }
    }

    private static void clearPadState() {
        synchronized (padLock) {
            padKeyButtons = padHatButtons = padKeyTriggers = padAxisLt = padAxisRt = 0;
        }
    }

    private static boolean isPadSource(int source) {
        return (source & InputDevice.SOURCE_GAMEPAD) == InputDevice.SOURCE_GAMEPAD
            || (source & InputDevice.SOURCE_JOYSTICK) == InputDevice.SOURCE_JOYSTICK
            || (source & InputDevice.SOURCE_DPAD) == InputDevice.SOURCE_DPAD;
    }

    private static int padButtonMask(int keyCode) {
        switch (keyCode) {
            case KeyEvent.KEYCODE_DPAD_UP: return 0x1;
            case KeyEvent.KEYCODE_DPAD_DOWN: return 0x2;
            case KeyEvent.KEYCODE_DPAD_LEFT: return 0x4;
            case KeyEvent.KEYCODE_DPAD_RIGHT: return 0x8;
            case KeyEvent.KEYCODE_BUTTON_START: return 0x10;
            case KeyEvent.KEYCODE_BUTTON_SELECT: return 0x20;
            case KeyEvent.KEYCODE_BUTTON_THUMBL: return 0x40;
            case KeyEvent.KEYCODE_BUTTON_THUMBR: return 0x80;
            case KeyEvent.KEYCODE_BUTTON_L1: return 0x100;
            case KeyEvent.KEYCODE_BUTTON_R1: return 0x200;
            case KeyEvent.KEYCODE_BUTTON_A: return 0x1000;
            case KeyEvent.KEYCODE_BUTTON_B: return 0x2000;
            case KeyEvent.KEYCODE_BUTTON_X: return 0x4000;
            case KeyEvent.KEYCODE_BUTTON_Y: return 0x8000;
            default: return 0;
        }
    }

    @Override
    public boolean dispatchKeyEvent(KeyEvent event) {
        if (padCapture && isPadSource(event.getSource())) {
            int code = event.getKeyCode();
            int mask = padButtonMask(code);
            int trigger = code == KeyEvent.KEYCODE_BUTTON_L2 ? 1 : (code == KeyEvent.KEYCODE_BUTTON_R2 ? 2 : 0);
            if (mask != 0 || trigger != 0) {
                int action = event.getAction();
                if (action == KeyEvent.ACTION_DOWN || action == KeyEvent.ACTION_UP) {
                    boolean down = action == KeyEvent.ACTION_DOWN;
                    synchronized (padLock) {
                        if (mask != 0) padKeyButtons = down ? (padKeyButtons | mask) : (padKeyButtons & ~mask);
                        if (trigger != 0) padKeyTriggers = down ? (padKeyTriggers | trigger) : (padKeyTriggers & ~trigger);
                    }
                }
                // Consumed: B must not fall back to BACK, A must not submit UI buttons.
                return true;
            }
        }
        return super.dispatchKeyEvent(event);
    }

    @Override
    public boolean dispatchGenericMotionEvent(MotionEvent event) {
        if (padCapture && event.getAction() == MotionEvent.ACTION_MOVE
            && (event.getSource() & InputDevice.SOURCE_JOYSTICK) == InputDevice.SOURCE_JOYSTICK) {
            float hatX = event.getAxisValue(MotionEvent.AXIS_HAT_X);
            float hatY = event.getAxisValue(MotionEvent.AXIS_HAT_Y);
            int hat = 0;
            if (hatY < -0.5f) hat |= 0x1;
            if (hatY > 0.5f) hat |= 0x2;
            if (hatX < -0.5f) hat |= 0x4;
            if (hatX > 0.5f) hat |= 0x8;
            // Pads report triggers either as L/RTRIGGER or as BRAKE/GAS.
            float lt = Math.max(event.getAxisValue(MotionEvent.AXIS_LTRIGGER), event.getAxisValue(MotionEvent.AXIS_BRAKE));
            float rt = Math.max(event.getAxisValue(MotionEvent.AXIS_RTRIGGER), event.getAxisValue(MotionEvent.AXIS_GAS));
            synchronized (padLock) {
                padHatButtons = hat;
                padAxisLt = Math.max(0, Math.min(255, Math.round(lt * 255f)));
                padAxisRt = Math.max(0, Math.min(255, Math.round(rt * 255f)));
            }
            // Consumed so the hat is not also turned into synthetic DPAD key repeats.
            return true;
        }
        return super.dispatchGenericMotionEvent(event);
    }

    @Override
    public void onWindowFocusChanged(boolean hasFocus) {
        super.onWindowFocusChanged(hasFocus);
        // A key released while unfocused never reaches us; never leave a lane held.
        if (!hasFocus) clearPadState();
    }

    //public static void clearMapParam() {
    //}

    //public static String getMapParam() {
    //    return "";
    //}

    //private static void saveDecoMapParam(Uri uri) {
    //}

    /*@Override // com.unity3d.player.UnityPlayerActivity, android.app.Activity
    protected void onCreate(Bundle bundle) {
        super.onCreate(bundle);
        Intent intent = getIntent();
        if (intent != null) {
            callAuthenticationMethod(intent);
        }
    }*/

    /*@Override // com.unity3d.player.UnityPlayerActivity, android.app.Activity
    protected void onNewIntent(Intent intent) {
        super.onNewIntent(intent);
        setIntent(intent);
        if (intent != null) {
            callAuthenticationMethod(intent);
        }
    }*/

    /*private void callAuthenticationMethod(Intent intent) {
        if ("android.intent.action.VIEW".equals(intent.getAction())) {
            Uri data = intent.getData();
            if (data.getHost().equals(TWITTER_CALLBACK)) {
                if (data.getPath().equals(CREATE_PLAYER_PATH)) {
                    SakashoTwitter.callCreatePlayerFromTwitterAfterOAuth();
                    return;
                } else {
                    if (data.getPath().equals(LINK_WITH_PATH)) {
                        SakashoTwitter.callLinkWithTwitterAfterOAuth();
                        return;
                    }
                    return;
                }
            }
            if (data.getHost().equals(LINE_CALLBACK)) {
                if (data.getPath().equals(CREATE_PLAYER_PATH)) {
                    SakashoLine.callCreatePlayerFromLineAfterOAuth();
                    return;
                } else {
                    if (data.getPath().equals(LINK_WITH_PATH)) {
                        SakashoLine.callLinkWithLineAfterOAuth();
                        return;
                    }
                    return;
                }
            }
            if (data.getHost().equals(FACEBOOK_CALLBACK)) {
                String queryParameter = data.getQueryParameter("h");
                if (data.getPath().equals(CREATE_PLAYER_PATH)) {
                    SakashoFacebookWithBrowser.callCreatePlayerFromFacebookAfterOAuth(queryParameter);
                    return;
                } else {
                    if (data.getPath().equals(LINK_WITH_PATH)) {
                        SakashoFacebookWithBrowser.callLinkWithFacebookAfterOAuth(queryParameter);
                        return;
                    }
                    return;
                }
            }
            Adjust.appWillOpenUrl(data, getApplicationContext());
        }
    }*/

    @Override // com.unity3d.player.UnityPlayerActivity, android.app.Activity
    protected void onResume() {
        super.onResume();
        setActive(true);
        /*((AudioManager) getSystemService("audio")).requestAudioFocus(new AudioManager.OnAudioFocusChangeListener() { // from class: jp.co.xeen.xeapp.OverrideUnityPlayerNativeActivity.1
            @Override // android.media.AudioManager.OnAudioFocusChangeListener
            public void onAudioFocusChange(int i) {
            }
        }, 3, 1);*/
    }

    @Override // com.unity3d.player.UnityPlayerActivity, android.app.Activity
    protected void onPause() {
        super.onPause();
        setActive(false);
        clearPadState();
        /*((AudioManager) getSystemService("audio")).abandonAudioFocus(new AudioManager.OnAudioFocusChangeListener() { // from class: jp.co.xeen.xeapp.OverrideUnityPlayerNativeActivity.2
            @Override // android.media.AudioManager.OnAudioFocusChangeListener
            public void onAudioFocusChange(int i) {
            }
        });*/
    }

    @Override // android.app.Activity
    public void onRequestPermissionsResult(int i, String[] strArr, int[] iArr) {
        m_result = 1;
        if (i != 0) {
            return;
        }
        m_result = 2;
        if (iArr.length > 0 && iArr[0] == 0) {
            UnityPlayer.UnitySendMessage("UniAndroidPermission", "OnPermit", "");
            m_result = 3;
        } else {
            UnityPlayer.UnitySendMessage("UniAndroidPermission", "NotPermit", "");
            m_result = 4;
        }
    }

    FileLoadCallback loadCallbacks;

    public void setLoadCallbacks(FileLoadCallback callback) {
        loadCallbacks = callback;
    }

    @Override
    public void onActivityResult(int requestCode, 
                int resultCode, 
                Intent data)
    {
        if(requestCode == 0 && loadCallbacks != null)
        {
            if(resultCode == RESULT_OK)
            {
                Uri uri = data.getData();
                try
                {
                    byte[] myText = readDataFromUri( uri);
                    loadCallbacks.onSuccess(new ReadData(myText));
                }
                catch(IOException e) {
                    e.printStackTrace();
                    loadCallbacks.onError(("Load error"));    
                }
            }
            else
            {
                loadCallbacks.onError(("Load error"));
            }
        }
    }
    
    public String readTextFromUri(Uri uri) throws IOException
    {
        StringBuilder stringBuilder = new StringBuilder();
        try (InputStream inputStream =
                    getContentResolver().openInputStream(uri);
            BufferedReader reader = new BufferedReader(
                    new InputStreamReader(Objects.requireNonNull(inputStream)))) {
            String line;
            while ((line = reader.readLine()) != null) {
                stringBuilder.append(line);
            }
        }
        return stringBuilder.toString();
    }
    
    public byte[] readDataFromUri(Uri uri) throws IOException
    {
        byte[] res = null;
        try (InputStream inputStream =
                    getContentResolver().openInputStream(uri);)
        {
            ByteArrayOutputStream buffer = new ByteArrayOutputStream();

            int nRead;
            byte[] data = new byte[16384];

            while ((nRead = inputStream.read(data, 0, data.length)) != -1) {
                buffer.write(data, 0, nRead);
            }

            res = buffer.toByteArray();
        }
        return res;
    }

    /*public static int GetResultNo() {
        return m_result;
    }*/

    public static void setActive(boolean z) {
        active = z;
    }

    public static boolean isActive() {
        return active;
    }
}