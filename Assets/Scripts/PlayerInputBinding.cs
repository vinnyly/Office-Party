using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.SceneManagement;

public enum PlayerControlMode
{
    None,
    Wasd,
    Arrows,
    WaitingForGamepad,
    RemoteGamepad
}

public struct PlayerSlotState
{
    public PlayerControlMode mode;
    public int gamepadDeviceId;
    public string deviceLabel;

    public bool IsReady =>
        mode == PlayerControlMode.Wasd ||
        mode == PlayerControlMode.Arrows ||
        mode == PlayerControlMode.RemoteGamepad;

    public bool IsDeviceAvailable => mode != PlayerControlMode.RemoteGamepad ||
        InputSystem.GetDeviceById(gamepadDeviceId) is Gamepad;

    public void Clear()
    {
        mode = PlayerControlMode.None;
        gamepadDeviceId = InputDevice.InvalidDeviceId;
        deviceLabel = "";
    }
}

public static class PlayerSelectionSession
{
    public enum IntroScreen
    {
        Cutscene,
        PlayerSelect,
        MainMenu,
        GameSelect
    }

    private const string IntroSceneName = "Intro Cutscene Outside";
    private static PlayerSlotState[] confirmed;
    private static IntroScreen requestedScreen;
    private static string requestedReturnScene;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Reset()
    {
        confirmed = null;
        requestedScreen = IntroScreen.Cutscene;
        requestedReturnScene = null;
    }

    public static void Save(PlayerSlotState[] slots)
    {
        confirmed = (PlayerSlotState[])slots.Clone();
        for (int i = 0; i < confirmed.Length; i++)
            if (!confirmed[i].IsReady) confirmed[i].Clear();
    }

    public static bool CopyTo(PlayerSlotState[] slots)
    {
        if (confirmed == null) return false;
        confirmed.CopyTo(slots, 0);
        return true;
    }

    public static void OpenInIntro(IntroScreen screen)
    {
        requestedScreen = screen;
        string currentScene = SceneManager.GetActiveScene().name;
        requestedReturnScene = screen == IntroScreen.PlayerSelect && currentScene != IntroSceneName ? currentScene : null;
        SceneManager.LoadSceneAsync(IntroSceneName);
    }

    public static (IntroScreen screen, string returnScene) TakeIntroRequest()
    {
        var request = (requestedScreen, requestedReturnScene);
        requestedScreen = IntroScreen.Cutscene;
        requestedReturnScene = null;
        return request;
    }
}

public static class RemoteGamepadUtility
{
    public static bool IsRemoteGamepad(InputDevice device, out Gamepad gamepad)
    {
        gamepad = device as Gamepad;

        if (gamepad == null)
            return false;

        bool matchesName =
            !string.IsNullOrEmpty(gamepad.name) &&
            gamepad.name.StartsWith("XInputController", StringComparison.OrdinalIgnoreCase);

        bool matchesLayout =
            !string.IsNullOrEmpty(gamepad.layout) &&
            gamepad.layout.StartsWith("XInputController", StringComparison.OrdinalIgnoreCase);

        return matchesName || matchesLayout;
    }

    public static bool HasPairingInput(Gamepad gamepad)
    {
        if (gamepad == null)
            return false;

        var controls = gamepad.allControls;

        for (int i = 0; i < controls.Count; i++)
        {
            if (controls[i] is ButtonControl button && button.wasPressedThisFrame)
                return true;
        }

        return gamepad.leftStick.ReadValue().sqrMagnitude >= 0.25f ||
               gamepad.rightStick.ReadValue().sqrMagnitude >= 0.25f;
    }
}
