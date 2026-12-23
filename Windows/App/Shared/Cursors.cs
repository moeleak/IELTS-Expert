using System.Runtime.CompilerServices;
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

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_ProtectedCursor")]
    private static extern void SetProtectedCursor(UIElement element, InputCursor cursor);
}
