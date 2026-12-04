using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace MxU.Slides.Windows.Views;

/// <summary>
/// Buttons the show depends on (the Clear buttons, the Bible window's Show) act the moment the
/// mouse goes <b>down</b> on them, not when it comes back up.
/// <para>
/// An ordinary WPF button only "clicks" when the mouse is let go, and only if the button still
/// holds the mouse and the pointer is still over it. Anything that happens in between (the button
/// moving because the panel scrolled or the layout changed, another window taking the mouse) loses
/// the click without a word, and the operator sees a button that "did nothing". A press that acts
/// at once has no "in between". It is also how broadcast desks behave: the picture changes when
/// the key goes down.
/// </para>
/// <para>
/// Why: in a live show the Clear panel's "Overlays F4" and the Bible window's "Show" each ignored
/// a first click. That could not be reproduced afterwards (every first click worked, with the real
/// mouse, on the development PC), so this is a safeguard against the whole family of causes, not a
/// proven cure. Each press is also written to the log ("Clear button: Overlays", "Bible: Show"),
/// so if it happens again the log says whether the click reached the app.
/// </para>
/// In XAML the same thing is <c>ClickMode="Press"</c> (the Clear buttons' style, LiveShowControls.xaml).
/// </summary>
public static class ShowButtons
{
    public static T AnswerOnPress<T>(T button) where T : ButtonBase
    {
        button.ClickMode = ClickMode.Press;
        return button;
    }
}
