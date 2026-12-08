"""Source-level regression for the Android gamepad edition (UMO_ANDROID_PAD).

Checks, per gameplay method, that:
  * the pad edition compiles to the same code as the Windows build
    (lane input, long/slide release rules, judgement assistance), and
  * the regular Android build compiles to the same code as before.
It verifies build branches only, not real controller timing on a device.
"""
import subprocess
from pathlib import Path

from test_pc_tail_rules import preprocess, tokens

ROOT = Path(__file__).resolve().parents[2]
BASELINE = "e0a513ec"  # main before the gamepad edition
SCRIPTS = "Unity/Assets/UMAssets/Scripts/"
WINDOWS = {"UNITY_STANDALONE", "UNITY_STANDALONE_WIN"}
ANDROID = {"UNITY_ANDROID"}
PAD = {"UNITY_ANDROID", "UMO_ANDROID_PAD"}

# (file, start marker, end marker)
METHODS = [
    ("XeApp/Game/RhythmGame/RNoteOwner.cs", "public void EndedTouch(", "public void ReleaseLine("),
    ("XeApp/Game/RhythmGame/RNoteOwner.cs", "public void NeutralTouch(", "public void CheckInputCallback("),
    ("XeApp/Game/RhythmGame/RNoteResultJudge.cs", "public RhythmGameConsts.NoteResult CalcEvaluation(", "return RhythmGameConsts.NoteResult.Exempt;"),
    ("XeApp/Game/RhythmGame/RhythmGamePlayer.cs", "public void BeganTouchEventCallback(", "public void EndedTouchEventCallback("),
    ("XeApp/Game/RhythmGame/RhythmGameInputPerformer.cs", "private void CheckInput()", "private void CheckInputFromTouchInfo("),
    ("XeSys/InputManager.cs", "void KeyboardAction()", "public KeyTouchInfoRecord GetKeyTouchInfoRecord("),
]


def section(text, start, end):
    return text.split(start, 1)[1].split(end, 1)[0]


def current(path):
    return (ROOT / SCRIPTS / path).read_text(encoding="utf-8-sig")


def baseline(path):
    return subprocess.check_output(["git", "show", BASELINE + ":" + SCRIPTS + path], cwd=ROOT).decode("utf-8-sig")


def main():
    for path, start, end in METHODS:
        # Whole file: the regular Android build must compile exactly as before.
        assert tokens(preprocess(current(path), ANDROID)) == tokens(preprocess(baseline(path), ANDROID)), "regular Android changed: " + path
        now = section(current(path), start, end)
        if "InputManager" in path:
            # Pad and Windows share the UMOPcRuntime path; only the desktop debugger hook differs.
            pad, win = preprocess(now, PAD), preprocess(now, WINDOWS)
            assert "UMOPcRuntime.ReadTransition" in pad and "keysTocheck" not in pad
            assert tokens(win).replace("UMODebugger.Instance.AddInputInfo(keyTouchInfo,phase);", "") == tokens(pad)
            continue
        assert tokens(preprocess(now, PAD)) == tokens(preprocess(now, WINDOWS)), "pad differs from Windows: " + path + " " + start

    # The pad edition must also run the key path on Android (touch stays enabled).
    manager = current("XeSys/InputManager.cs")
    update = section(manager, "private void Update()", "private void UpdateAcceleration()")
    assert "KeyboardAction();" in preprocess(update, PAD).split("else")[0]
    assert "KeyboardAction();" not in preprocess(update, ANDROID)
    assert "class KeyTouchInfoRecord" in preprocess(manager, PAD)
    assert "class KeyTouchInfoRecord" not in preprocess(manager, ANDROID)

    runtime = (ROOT / "Unity/Assets/Scripts/UMOPcRuntime.cs").read_text(encoding="utf-8-sig")
    assert "getPadState" in preprocess(runtime, PAD) and "xinput1_4" not in preprocess(runtime, PAD)
    assert preprocess(runtime, ANDROID).strip() == "", "regular Android must not include UMOPcRuntime"
    assert "xinput1_4" in preprocess(runtime, WINDOWS)
    print("PASS: pad edition uses the Windows input/judgement code; regular Android unchanged.")


if __name__ == "__main__":
    main()
