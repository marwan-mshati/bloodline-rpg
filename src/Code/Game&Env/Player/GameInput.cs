using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

public static class GameInput
{
    public const string Horizontal = "Horizontal";
    public const string Vertical = "Vertical";
    public const string MoveLeft = "Move Left";
    public const string MoveRight = "Move Right";
    public const string MoveForward = "Move Forward";
    public const string MoveBackward = "Move Backward";
    public const string Jump = "Jump";
    public const string Sprint = "Sprint";
    public const string Stealth = "Stealth";
    public const string Inventory = "Inventory";
    public const string Workers = "Workers";
    public const string Journal = "Journal";
    public const string Attributes = "Attributes";
    public const string Respawn = "Respawn";
    public const string Cancel = "Cancel";
    public const string Hotbar1 = "Hotbar 1";
    public const string Hotbar2 = "Hotbar 2";
    public const string Hotbar3 = "Hotbar 3";
    public const string Hotbar4 = "Hotbar 4";
    public const string Hotbar5 = "Hotbar 5";
    public const string UseItem = "Use Item";
    public const string PrimaryAction = "Primary Action";
    public const string SecondaryAction = "Secondary Action";
    public const string TertiaryAction = "Tertiary Action";
    public const string MouseX = "Mouse X";
    public const string MouseY = "Mouse Y";
    public const string MouseScrollWheel = "Mouse ScrollWheel";
    public const string ToggleHUD = "ToggleHUD"; // bind to T

    private static readonly string[] HotbarActions =
    {
        Hotbar1,
        Hotbar2,
        Hotbar3,
        Hotbar4,
        Hotbar5
    };

    public static bool GetButton(string actionName)
    {
        return !string.IsNullOrWhiteSpace(actionName) && Input.GetButton(actionName);
    }

    public static bool GetButton(PromptType promptType)
    {
        return GetButton(GetActionName(promptType));
    }

    public static bool GetButtonDown(string actionName)
    {
        return !string.IsNullOrWhiteSpace(actionName) && Input.GetButtonDown(actionName);
    }

    public static bool GetButtonDown(PromptType promptType)
    {
        return GetButtonDown(GetActionName(promptType));
    }

    public static bool GetButtonUp(string actionName)
    {
        return !string.IsNullOrWhiteSpace(actionName) && Input.GetButtonUp(actionName);
    }

    public static bool GetButtonUp(PromptType promptType)
    {
        return GetButtonUp(GetActionName(promptType));
    }

    public static float GetAxis(string axisName)
    {
        return string.IsNullOrWhiteSpace(axisName) ? 0f : Input.GetAxis(axisName);
    }

    public static float GetAxisRaw(string axisName)
    {
        return string.IsNullOrWhiteSpace(axisName) ? 0f : Input.GetAxisRaw(axisName);
    }

    public static Vector2 GetMovementVector()
    {
        return new Vector2(GetAxisRaw(Horizontal), GetAxisRaw(Vertical));
    }

    public static Vector2 GetLookDelta()
    {
#if ENABLE_INPUT_SYSTEM
        if (Mouse.current != null)
            return Mouse.current.delta.ReadValue();
#endif
        return new Vector2(GetAxis(MouseX), GetAxis(MouseY));
    }

    public static bool TryGetHotbarSlotPressedThisFrame(int slotCount, out int index)
    {
        int maxSlots = Mathf.Clamp(slotCount, 0, HotbarActions.Length);
        for (int i = 0; i < maxSlots; i++)
        {
            if (GetButtonDown(HotbarActions[i]))
            {
                index = i;
                return true;
            }
        }

        index = -1;
        return false;
    }

    public static string GetActionName(PromptType promptType)
    {
        return promptType switch
        {
            PromptType.Primary => PrimaryAction,
            PromptType.Secondary => SecondaryAction,
            PromptType.Tertiary => TertiaryAction,
            PromptType.UseItem => UseItem,
            PromptType.Jump => Jump,
            PromptType.Sprint => Sprint,
            PromptType.Stealth => Stealth,
            PromptType.Inventory => Inventory,
            PromptType.Journal => Journal,
            PromptType.Attributes => Attributes,
            PromptType.Respawn => Respawn,
            PromptType.Cancel => Cancel,
            PromptType.MoveLeft => MoveLeft,
            PromptType.MoveRight => MoveRight,
            PromptType.MoveForward => MoveForward,
            PromptType.MoveBackward => MoveBackward,
            _ => string.Empty
        };
    }

    public static string GetDisplayName(PromptType promptType)
    {
        return GetDisplayName(GetActionName(promptType));
    }

    public static string GetDisplayName(string actionName)
    {
        return actionName switch
        {
            PrimaryAction => "LMB",
            SecondaryAction => "E",
            TertiaryAction => "X",
            UseItem => "RMB",
            Jump => "Space",
            Sprint => "Shift",
            Stealth => "Ctrl",
            Inventory => "Tab",
            Journal => "J",
            Attributes => "M",
            Respawn => "R",
            Cancel => "Esc",
            Hotbar1 => "1",
            Hotbar2 => "2",
            Hotbar3 => "3",
            Hotbar4 => "4",
            Hotbar5 => "5",
            MoveLeft => "A",
            MoveRight => "D",
            MoveForward => "W",
            MoveBackward => "S",
            MouseScrollWheel => "Scroll",
            _ => actionName
        };
    }

    public static string GetMovementKeysDisplayName()
    {
        return "WASD";
    }

    public static string GetArrowKeysDisplayName()
    {
        return "Arrows";
    }

    public static bool IsDirectionalClusterDisplayName(string displayName)
    {
        if (string.IsNullOrWhiteSpace(displayName))
            return false;

        return string.Equals(displayName, GetMovementKeysDisplayName(), System.StringComparison.OrdinalIgnoreCase)
            || string.Equals(displayName, GetArrowKeysDisplayName(), System.StringComparison.OrdinalIgnoreCase);
    }
}
