using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace OpenWigi.Viewer.Views;

/// <summary>
/// As cores e as peças de tela do Viewer: azul-marinho com laranja e âmbar, as mesmas do logo
/// (assets/branding/README.md), para não confundir com o Manager.
/// </summary>
public static class ViewerTheme
{
    public static readonly IBrush Window = Brush("#0F1730");
    public static readonly IBrush Nav = Brush("#0B1229");
    public static readonly IBrush Card = Brush("#16234A");
    public static readonly IBrush CardBorder = Brush("#22325C");
    public static readonly IBrush Selected = Brush("#1C2A52");
    public static readonly IBrush Text = Brush("#E6EAF5");
    public static readonly IBrush Muted = Brush("#8FA3C9");
    public static readonly IBrush Accent = Brush("#FFC53D");
    public static readonly IBrush OnAccent = Brush("#1A1300");
    public static readonly IBrush Error = Brush("#FF8A5B");
    public static readonly IBrush Good = Brush("#5BE3A8");
    public static readonly Color AccentColor = Color.Parse("#FFC53D");

    private static IBrush Brush(string hex) => new SolidColorBrush(Color.Parse(hex));

    /// <summary>Título da página e a linha de explicação embaixo.</summary>
    public static StackPanel PageTitle(string title, string subtitle) => new()
    {
        Spacing = 2,
        Children =
        {
            new TextBlock { Text = title, FontSize = 22, FontWeight = FontWeight.SemiBold, Foreground = Text },
            new TextBlock { Text = subtitle, FontSize = 13, Foreground = Muted, TextWrapping = TextWrapping.Wrap },
        },
    };

    public static Border CardOf(Control child, Thickness? padding = null) => new()
    {
        Background = Card,
        BorderBrush = CardBorder,
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(12),
        Padding = padding ?? new Thickness(14),
        Child = child,
    };

    /// <summary>O botão principal da tela (âmbar).</summary>
    public static Button Primary(string text)
    {
        var button = new Button
        {
            Content = text,
            Background = Accent,
            Foreground = OnAccent,
            FontWeight = FontWeight.SemiBold,
            CornerRadius = new CornerRadius(7),
            Padding = new Thickness(14, 7),
        };
        return button;
    }

    public static Button Secondary(string text) => new()
    {
        Content = text,
        CornerRadius = new CornerRadius(7),
        Padding = new Thickness(12, 6),
    };

    /// <summary>A etiqueta de estado do card ("Na tela", "Fechado"...).</summary>
    public static Border Chip(string text, string background, string foreground) => new()
    {
        Background = Brush(background),
        CornerRadius = new CornerRadius(20),
        Padding = new Thickness(9, 3),
        VerticalAlignment = VerticalAlignment.Center,
        Child = new TextBlock { Text = text, FontSize = 11.5, Foreground = Brush(foreground) },
    };

    /// <summary>Uma linha de Ajustes: título, explicação e o controle à direita.</summary>
    public static Control SettingRow(string title, string? detail, Control control, TextBlock? detailBlock = null)
    {
        var text = new StackPanel { Spacing = 1, VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(new TextBlock { Text = title, FontSize = 14, Foreground = Text, TextWrapping = TextWrapping.Wrap });
        if (detailBlock is not null)
            text.Children.Add(detailBlock);
        else if (detail is not null)
            text.Children.Add(new TextBlock { Text = detail, FontSize = 12, Foreground = Muted, TextWrapping = TextWrapping.Wrap });
        control.VerticalAlignment = VerticalAlignment.Center;
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 16, Margin = new Thickness(0, 10) };
        Grid.SetColumn(control, 1);
        grid.Children.Add(text);
        grid.Children.Add(control);
        return grid;
    }

    /// <summary>Um grupo de Ajustes com o nome em maiúsculas e as linhas separadas por um traço.</summary>
    public static Border Section(string name, params Control[] rows)
    {
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock
        {
            Text = name.ToUpperInvariant(),
            FontSize = 11.5,
            FontWeight = FontWeight.SemiBold,
            LetterSpacing = 1,
            Foreground = Muted,
            Margin = new Thickness(0, 4, 0, 2),
        });
        for (var i = 0; i < rows.Length; i++)
        {
            if (i > 0)
                panel.Children.Add(new Border { Height = 1, Background = CardBorder });
            panel.Children.Add(rows[i]);
        }
        return CardOf(panel, new Thickness(16, 10));
    }

    /// <summary>Chave liga/desliga sem o texto "On/Off" ao lado.</summary>
    public static ToggleSwitch Switch(bool value) => new() { IsChecked = value, OnContent = null, OffContent = null, MinWidth = 0 };
}
