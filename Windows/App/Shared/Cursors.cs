using System.Runtime.CompilerServices;
using Microsoft.UI.Content;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;

namespace IELTSExpert.Shared;

/// <summary>What the pointer looks like above a control.</summary>
internal static class Cursors
{
    public static readonly InputCursor Arrow = InputSystemCursor.Create(InputSystemCursorShape.Arrow);
    public static readonly InputCursor Text = InputSystemCursor.Create(InputSystemCursorShape.IBeam);
    public static readonly InputCursor Hand = InputSystemCursor.Create(InputSystemCursorShape.Hand);

    /// <summary>WinUI lets only the control itself choose its cursor, and a RichTextBlock can't have subclasses.</summary>
    public static void ShowCursor(this UIElement element, InputCursor cursor) => SetProtectedCursor(element, cursor);

    /// <summary>In a flyout with a window of its own, WinUI never changes the cursor, not even above a text field.</summary>
    /// <param name="field">Inside a flyout that isn't open yet.</param>
    public static void ShowTextCursorInOwnWindow(this UIElement field)
    {
        var others = ContentIsland.FindAllForCurrentThread().Select(island => island.Id).ToHashSet();
        void Show(InputCursor cursor)
        {
            foreach (var island in ContentIsland.FindAllForCurrentThread().Where(island => !others.Contains(island.Id))) InputPointerSource.GetForIsland(island).Cursor = cursor;
        }
        field.PointerEntered += (_, _) => Show(Text);
        field.PointerExited += (_, _) => Show(Arrow);
    }

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_ProtectedCursor")]
    private static extern void SetProtectedCursor(UIElement element, InputCursor cursor);
}
