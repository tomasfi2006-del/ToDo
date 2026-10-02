using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Teta.Models;
using Windows.UI.ViewManagement;

namespace Teta;

/// <summary>
/// A tag as a pill in its own colour (see <see cref="TagShades"/>), with an optional count and ×.
/// It repaints itself when the theme or the tag's colour changes. Its template is in Styles.xaml.
/// </summary>
public sealed partial class TagBadge : Control
{
    public static readonly DependencyProperty TagNameProperty = DependencyProperty.Register(
        nameof(TagName), typeof(string), typeof(TagBadge), new PropertyMetadata("", (d, _) => ((TagBadge)d).Update()));

    public static readonly DependencyProperty LookProperty = DependencyProperty.Register(
        nameof(Look), typeof(TagLook), typeof(TagBadge), new PropertyMetadata(TagLook.Tinted, (d, _) => ((TagBadge)d).Paint()));

    public static readonly DependencyProperty CountProperty = DependencyProperty.Register(
        nameof(Count), typeof(int), typeof(TagBadge), new PropertyMetadata(0, (d, _) => ((TagBadge)d).Update()));

    public static readonly DependencyProperty CanRemoveProperty = DependencyProperty.Register(
        nameof(CanRemove), typeof(bool), typeof(TagBadge), new PropertyMetadata(false, (d, _) => ((TagBadge)d).Update()));

    public static readonly DependencyProperty RemoveTipProperty = DependencyProperty.Register(
        nameof(RemoveTip), typeof(string), typeof(TagBadge), new PropertyMetadata("Tirar a etiqueta", (d, _) => ((TagBadge)d).Update()));

    private static readonly AccessibilitySettings Accessibility = new();
    private static readonly UISettings SystemColors = new();
    // Brushes are shared by every badge of the same colour, look and theme.
    private static readonly Dictionary<(int Color, TagLook Look, bool Dark), (Brush Fill, Brush Stroke, Brush Text)> Cache = [];

    private TextBlock? _count;
    private Button? _remove;
    private bool _following;

    public TagBadge()
    {
        Loaded += (_, _) => Follow(true);
        Unloaded += (_, _) => Follow(false);
        ActualThemeChanged += (_, _) => Paint();
    }

    /// <summary>The × was clicked. The sender is the badge, whose data is the tag.</summary>
    public event RoutedEventHandler? RemoveClick;

    /// <summary>The tag, without the '#'.</summary>
    public string TagName
    {
        get => (string)GetValue(TagNameProperty);
        set => SetValue(TagNameProperty, value);
    }

    public TagLook Look
    {
        get => (TagLook)GetValue(LookProperty);
        set => SetValue(LookProperty, value);
    }

    /// <summary>Shown as "· 2" after the name; 0 shows nothing.</summary>
    public int Count
    {
        get => (int)GetValue(CountProperty);
        set => SetValue(CountProperty, value);
    }

    /// <summary>Whether the badge has a × to take the tag off.</summary>
    public bool CanRemove
    {
        get => (bool)GetValue(CanRemoveProperty);
        set => SetValue(CanRemoveProperty, value);
    }

    /// <summary>The tooltip of the ×.</summary>
    public string RemoveTip
    {
        get => (string)GetValue(RemoveTipProperty);
        set => SetValue(RemoveTipProperty, value);
    }

    protected override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        if (_remove is not null)
            _remove.Click -= Remove_Click;
        _count = GetTemplateChild("CountText") as TextBlock;
        _remove = GetTemplateChild("RemoveButton") as Button;
        if (_remove is not null)
            _remove.Click += Remove_Click;
        Update();
    }

    private void Update()
    {
        if (_count is not null)
        {
            _count.Text = $"· {Count}";
            _count.Visibility = Ui.Visible(Count > 0);
        }
        if (_remove is not null)
        {
            _remove.Visibility = Ui.Visible(CanRemove);
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(_remove, Ui.RemoveTagName(TagName));
            ToolTipService.SetToolTip(_remove, RemoveTip);
        }
        Paint();
    }

    private void Paint()
    {
        if (Accessibility.HighContrast)
        {
            // The system's own colours: the tag colours aren't among them.
            var active = Look == TagLook.Active;
            Background = active ? SystemBrush(UIElementType.Highlight) : null;
            BorderBrush = SystemBrush(active ? UIElementType.Highlight : UIElementType.WindowText);
            Foreground = SystemBrush(active ? UIElementType.HighlightText : UIElementType.WindowText);
            return;
        }

        var color = TagColors.Clamp(App.Store.ColorOf(TagName));
        var dark = ActualTheme == ElementTheme.Dark;
        if (!Cache.TryGetValue((color, Look, dark), out var brushes))
        {
            var paint = TagShades.For(color, Look, dark);
            Cache[(color, Look, dark)] = brushes = (Brush(paint.Fill, paint.FillAlpha), Brush(paint.Stroke, paint.StrokeAlpha), Brush(paint.Text, 1));
        }
        (Background, BorderBrush, Foreground) = brushes;
    }

    // Repaints when a tag's colour changes, for as long as the badge is on screen.
    private void Follow(bool on)
    {
        if (on == _following)
            return;
        _following = on;
        if (on)
        {
            App.Store.TagsChanged += Store_TagsChanged;
            Paint();
        }
        else
        {
            App.Store.TagsChanged -= Store_TagsChanged;
        }
    }

    private void Store_TagsChanged(object? sender, EventArgs e) => Paint();

    private void Remove_Click(object sender, RoutedEventArgs e) => RemoveClick?.Invoke(this, e);

    private static SolidColorBrush Brush(Rgb color, double alpha) =>
        new(Windows.UI.Color.FromArgb((byte)Math.Round(alpha * 255), color.R, color.G, color.B));

    private static SolidColorBrush SystemBrush(UIElementType type) => new(SystemColors.UIElementColor(type));
}
