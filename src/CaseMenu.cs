using UnityEngine;
using UnityEngine.InputSystem;

namespace LethalTrauma;

internal enum ClickKind { None, Move, Drop }

internal sealed class CaseMenu
{
    internal const int Width = 420, Height = 424;
    internal const int X = 58, Y = 64, W = 112, H = 112, Gap = 80;
    internal static int Left(int i) => X + i % 2 * (W + Gap);
    internal static int Top(int i) => Y + i / 2 * (H + 72);
    internal static float Scale => Mathf.Min(Screen.width / 465f, Mathf.Min(Screen.height/470f,
        Mathf.Clamp(Screen.height / 925f, .8f, 2.5f)));
    internal static float OriginX => (Screen.width - Width * Scale) * .5f;
    internal static float OriginY => (Screen.height - Height * Scale) * .5f;
    internal static int Cell(float x, float y)
    {
        for (int i = 0; i < MedicalKit.Size; i++)
            if (x >= Left(i) && y >= Top(i) && x < Left(i)+W && y < Top(i)+H) return i;
        return -1;
    }

    internal bool OverClose => MouseX>=371 && MouseX<411 && MouseY>=8 && MouseY<48;
    private CursorLockMode previousLock;
    private bool previousVisible, ignoreUntilUp;
    private ulong current = Cases.NoId;
    public bool Open => current != Cases.NoId;
    public int Hover { get; private set; } = -1;
    public int Drag { get; private set; } = -1;
    public int MouseX { get; private set; }
    public int MouseY { get; private set; }
    public bool Same(MedicalKit kit) => Open && current == kit.Id;

    internal void Show(MedicalKit kit)
    {
        if (!kit.Available || Open) return;
        current = kit.Id;
        previousLock = Cursor.lockState;
        previousVisible = Cursor.visible;
        ignoreUntilUp = Mouse.current != null && Mouse.current.leftButton.isPressed;
        FreeCursor();
    }

    internal void FreeCursor()
    {
        if (!Open) return;
        if (Cursor.lockState != CursorLockMode.None) Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    internal void Close()
    {
        if (!Open) return;
        current = Cases.NoId;
        Drag = Hover = -1;
        Cursor.lockState = previousLock;
        Cursor.visible = previousVisible;
    }

    // Hit testing and rendering share one scale and the same four cell rectangles.
    internal ClickKind Poll(MedicalKit kit, out int from, out int to)
    {
        from = to = -1;
        var mouse = Mouse.current;
        if (!Same(kit) || mouse == null) return ClickKind.None;
        var point = mouse.position.ReadValue();
        MouseX = Mathf.RoundToInt((point.x-OriginX)/Scale);
        MouseY = Mathf.RoundToInt((Screen.height-point.y-OriginY)/Scale);
        int x=MouseX,y=MouseY;
        Visor.Pointer(point,ref x,ref y);
        MouseX=x; MouseY=y;
        Hover = Cell(MouseX, MouseY);
        if (ignoreUntilUp)
        {
            ignoreUntilUp = mouse.leftButton.isPressed;
            return ClickKind.None;
        }
        if (mouse.leftButton.wasPressedThisFrame)
        {
            if (OverClose)
            {
                Close();
                return ClickKind.None;
            }
            if (Hover >= 0)
            {
                kit.Select(Hover);
                Drag = kit[Hover] == Supply.Empty ? -1 : Hover;
            }
        }
        if (mouse.rightButton.wasPressedThisFrame && Hover >= 0)
        {
            Drag = -1;
            from = Hover;
            kit.Select(from);
            return ClickKind.Drop;
        }
        if (Drag >= 0 && (mouse.leftButton.wasReleasedThisFrame || !mouse.leftButton.isPressed))
        {
            from = Drag;
            Drag = -1;
            to = Hover;
            if (to >= 0 && to != from) return ClickKind.Move;
            if (MouseX < 0 || MouseY < 0 || MouseX > Width || MouseY > Height) return ClickKind.Drop;
        }
        return ClickKind.None;
    }
}
