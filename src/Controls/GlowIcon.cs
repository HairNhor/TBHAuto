using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace TBHAutoStudio.Controls;

public sealed class GlowIcon : ContentControl
{
    public static readonly DependencyProperty GlyphProperty =
        DependencyProperty.Register(nameof(Glyph), typeof(string), typeof(GlowIcon),
            new PropertyMetadata("\uE945", OnVisualChanged));

    public static readonly DependencyProperty IconSizeProperty =
        DependencyProperty.Register(nameof(IconSize), typeof(double), typeof(GlowIcon),
            new PropertyMetadata(36.0, OnVisualChanged));

    public static readonly DependencyProperty AccentBrushProperty =
        DependencyProperty.Register(nameof(AccentBrush), typeof(Brush), typeof(GlowIcon),
            new PropertyMetadata(null, OnVisualChanged));

    public string Glyph
    {
        get => (string)GetValue(GlyphProperty);
        set => SetValue(GlyphProperty, value);
    }

    public double IconSize
    {
        get => (double)GetValue(IconSizeProperty);
        set => SetValue(IconSizeProperty, value);
    }

    public Brush AccentBrush
    {
        get => (Brush)GetValue(AccentBrushProperty);
        set => SetValue(AccentBrushProperty, value);
    }

    private readonly Border _badge;
    private readonly TextBlock _text;

    public GlowIcon()
    {
        Focusable = false;
        IsTabStop = false;

        _text = new TextBlock
        {
            FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            TextAlignment = TextAlignment.Center,
            Effect = new DropShadowEffect
            {
                Color = Color.FromRgb(0xFF, 0x3B, 0x5C),
                BlurRadius = 14,
                ShadowDepth = 0,
                Opacity = 0.55
            }
        };

        _badge = new Border
        {
            Background = new RadialGradientBrush(
                Color.FromArgb(0x38, 0xE1, 0x1D, 0x48),
                Color.FromArgb(0x10, 0x9F, 0x12, 0x39)),
            BorderBrush = new LinearGradientBrush(
                Color.FromArgb(0x66, 0xFF, 0x5C, 0x77),
                Color.FromArgb(0x1E, 0xE1, 0x1D, 0x48),
                45.0),
            BorderThickness = new Thickness(1),
            Child = _text
        };

        Content = _badge;
        SyncVisual();
    }

    private static void OnVisualChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is GlowIcon gi)
        {
            gi.SyncVisual();
        }
    }

    private void SyncVisual()
    {
        double sz = IconSize > 12 ? IconSize : 36;
        _badge.Width = sz;
        _badge.Height = sz;
        _badge.CornerRadius = new CornerRadius(sz * 0.30);
        _text.Text = Glyph ?? "";
        _text.FontSize = sz * 0.48;
        _text.Foreground = AccentBrush ?? new SolidColorBrush(Color.FromRgb(0xFF, 0x6B, 0x85));
    }
}
