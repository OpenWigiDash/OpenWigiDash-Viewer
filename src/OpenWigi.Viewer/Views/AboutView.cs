using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace OpenWigi.Viewer.Views;

/// <summary>A página Sobre (logo, versão e links).</summary>
public sealed class AboutView : UserControl
{
    public AboutView(ReleaseVersion? current, bool desktop = true)
    {
        var logo = new Image
        {
            Source = new Bitmap(AssetLoader.Open(new Uri("avares://OpenWigi.Viewer/Assets/logo.png"))),
            Width = 96,
            Height = 96,
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        var links = new WrapPanel { ItemSpacing = 8, LineSpacing = 8 };
        links.Children.Add(Link("Página do projeto", $"https://github.com/{ViewerUpdates.Repository}"));
        if (current is not null)
            links.Children.Add(Link("Novidades desta versão", $"https://github.com/{ViewerUpdates.Repository}/releases/tag/v{current}"));
        links.Children.Add(Link("OpenWigiDash Manager", "https://github.com/OpenWigiDash/OpenWigiDashManager"));

        Content = new ScrollViewer
        {
            Content = new StackPanel
            {
                Margin = desktop ? new Thickness(26, 22) : new Thickness(16),
                Spacing = 14,
                Children =
                {
                    logo,
                    ViewerTheme.PageTitle("OpenWigiDash Viewer", current is null ? "Versão de desenvolvimento" : $"Versão {current}"),
                    new TextBlock
                    {
                        Text = "Mostra os painéis do OpenWigiDash de outros PCs (ou deste) numa janela, num monitor pequeno " +
                            "ou no celular. Os toques voltam para o PC que desenha o painel.",
                        TextWrapping = TextWrapping.Wrap,
                        Foreground = ViewerTheme.Text,
                        MaxWidth = 560,
                        HorizontalAlignment = HorizontalAlignment.Left,
                    },
                    links,
                    new TextBlock { Text = "Código aberto, licença MIT.", FontSize = 12, Foreground = ViewerTheme.Muted },
                },
            },
        };
    }

    private Button Link(string text, string url)
    {
        var button = ViewerTheme.Secondary(text);
        button.Click += async (_, _) =>
        {
            if (TopLevel.GetTopLevel(this)?.Launcher is { } launcher)
                await launcher.LaunchUriAsync(new Uri(url));
        };
        return button;
    }
}
