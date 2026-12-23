// Everywhere in NotWin's code "Border" means Plate: a plain WPF Border does not exist for a screen reader, whatever
// name it is given, and nearly everything that can be pressed here is drawn as one. The other projects have the same
// line. (XAML still makes plain ones.)
global using Border = NotWin.Theme.Plate;

using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace NotWin.Theme;

/// <summary>
/// A Border that a screen reader can find: with the hand pointer it is a button that can be pressed, with only a name it
/// is a group. In a window marked with <see cref="KeysProperty"/> the buttons are also reached with Tab and pressed with
/// Enter or Space.
/// </summary>
public class Plate : System.Windows.Controls.Border
{
    /// <summary>Set on a window: everything in it that can be pressed can be reached from the keyboard.</summary>
    public static readonly DependencyProperty KeysProperty = DependencyProperty.RegisterAttached("Keys", typeof(bool), typeof(Plate),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.Inherits));

    /// <summary>
    /// On: it can be pressed although it keeps the arrow pointer, as everything on the dock does. Off: it cannot, although
    /// it has the hand (a bar that is dragged, where the place of the pointer matters).
    /// </summary>
    public static readonly DependencyProperty PressableProperty = DependencyProperty.RegisterAttached("Pressable", typeof(bool), typeof(Plate), new PropertyMetadata(false));

    public static void SetPressable(DependencyObject e, bool on) => e.SetValue(PressableProperty, on);
    public static bool GetPressable(DependencyObject e) => (bool)e.GetValue(PressableProperty);

    public static bool GetKeys(DependencyObject e) => (bool)e.GetValue(KeysProperty);
    public static void SetKeys(DependencyObject window, bool on) => window.SetValue(KeysProperty, on);

    public Plate() => Loaded += OnLoaded;

    private bool _keyed;

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_keyed || Focusable || !Reading.IsButton(this) || !(bool)GetValue(KeysProperty)) return;
        _keyed = true;
        (Focusable, FocusVisualStyle) = (true, Panel.PanelParts.Ring);
        KeyDown += (_, k) =>
        {
            if (k.Handled || k.OriginalSource != this || k.Key is not (Key.Enter or Key.Space) || k.IsRepeat || !IsHitTestVisible) return;
            k.Handled = true;
            Reading.Press(this);
        };
    }

    protected override AutomationPeer? OnCreateAutomationPeer() => Reading.PeerFor(this);

    // Every hover fades: whatever a style, a trigger or a MouseEnter handler makes of the fill happens inside this call.
    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        if (e.Property == IsMouseOverProperty) Shade.Change(this, BackgroundProperty, (bool)e.NewValue, () => base.OnPropertyChanged(e));
        else base.OnPropertyChanged(e);
    }
}

/// <summary>A Grid that a screen reader can find, as <see cref="Plate"/> is a Border.</summary>
public class PlateGrid : Grid
{
    protected override AutomationPeer? OnCreateAutomationPeer() => Reading.PeerFor(this);
}

/// <summary>A StackPanel that a screen reader can find: a mark and a word that are pressed together.</summary>
public class PlateRow : StackPanel
{
    protected override AutomationPeer? OnCreateAutomationPeer() => Reading.PeerFor(this);
}

/// <summary>What a screen reader is told about parts that NotWin draws itself.</summary>
internal static class Reading
{
    // By name: WPF makes its stock cursors when first asked, so two threads can hold two different hands.
    public static bool IsButton(FrameworkElement e) =>
        e.ReadLocalValue(Plate.PressableProperty) is bool set ? set : e.Cursor is { } c && (ReferenceEquals(c, Cursors.Hand) || c.ToString() == "Hand");

    public static AutomationPeer? PeerFor(FrameworkElement e) =>
        IsButton(e) || AutomationProperties.GetName(e).Length > 0 ? new Peer(e) : null;

    /// <summary>What it is called: its given name, else its tooltip, else the words in it.</summary>
    public static string NameOf(FrameworkElement e) =>
        AutomationProperties.GetName(e) is { Length: > 0 } given ? given
        : e.ToolTip is string { Length: > 0 } tip ? tip
        : string.Join(' ', Words(e)).Trim();

    private static IEnumerable<string> Words(DependencyObject parent)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is UIElement { Visibility: not Visibility.Visible }) continue;
            if (child is TextBlock { Text.Length: > 0 } t) yield return t.Text;
            else if (child is Notch.DotMatrix { Text.Length: > 0 } d) yield return d.Text;
            else foreach (var word in Words(child)) yield return word;
        }
    }

    /// <summary>The same as a click on it.</summary>
    public static void Press(FrameworkElement e)
    {
        foreach (var what in new[] { UIElement.MouseLeftButtonDownEvent, UIElement.MouseLeftButtonUpEvent })
            e.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left) { RoutedEvent = what, Source = e });
        if (Mouse.Captured is DependencyObject held && (ReferenceEquals(held, e) || e.IsAncestorOf(held))) Mouse.Capture(null);
    }

    private sealed class Peer(FrameworkElement e) : FrameworkElementAutomationPeer(e), IInvokeProvider
    {
        private FrameworkElement It => (FrameworkElement)Owner;

        protected override AutomationControlType GetAutomationControlTypeCore() => IsButton(It) ? AutomationControlType.Button : AutomationControlType.Group;
        protected override string GetClassNameCore() => IsButton(It) ? "Button" : "Group";
        protected override string GetNameCore() => NameOf(It);
        public override object? GetPattern(PatternInterface p) => p == PatternInterface.Invoke && IsButton(It) ? this : base.GetPattern(p);

        public void Invoke()
        {
            if (!IsEnabled()) throw new ElementNotEnabledException();
            It.Dispatcher.BeginInvoke(() => Press(It)); // it may open something that waits for an answer: the reader must not
        }
    }

    /// <summary>A real button whose face is drawn: its name is found the same way.</summary>
    internal sealed class ChipPeer(System.Windows.Controls.Button b) : ButtonAutomationPeer(b)
    {
        protected override string GetNameCore() => NameOf((FrameworkElement)Owner);
    }

    /// <summary>Something drawn that has words to say: a number in dots, a game's board.</summary>
    internal sealed class WordsPeer(FrameworkElement e, Func<string> words) : FrameworkElementAutomationPeer(e)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Text;
        protected override string GetClassNameCore() => "Text";
        protected override string GetNameCore() => words();
        protected override bool IsControlElementCore() => true;
    }
}
