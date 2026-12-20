using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace OpenWigi.Viewer.Views;

/// <summary>
/// A página Ajustes. No Windows: atualizações (com "Verificar agora" e a beta), abrir com o Windows e a pasta de dados.
/// No celular (sem <see cref="UpdateBar"/>): a versão e o link das releases, porque lá a atualização é pelo APK.
/// </summary>
public sealed class SettingsView : UserControl
{
    private readonly UpdateBar? _update;
    private readonly TextBlock _status = new() { FontSize = 12, Foreground = ViewerTheme.Muted, TextWrapping = TextWrapping.Wrap };
    private readonly Button _check = ViewerTheme.Secondary("Verificar agora");
    private string? _lastResult;

    public SettingsView(UpdateBar? update, ReleaseVersion? current)
    {
        _update = update;
        var desktop = update is not null;
        var sections = new StackPanel { Margin = desktop ? new Thickness(26, 22) : new Thickness(16), Spacing = 14 };
        sections.Children.Add(ViewerTheme.PageTitle("Ajustes", desktop ? "Valem para este computador." : "Valem para este aparelho."));
        if (update is null)
        {
            var releases = ViewerTheme.Secondary("Ver versões");
            releases.Click += async (_, _) =>
            {
                if (TopLevel.GetTopLevel(this)?.Launcher is { } launcher)
                    await launcher.LaunchUriAsync(new Uri($"https://github.com/{ViewerUpdates.Repository}/releases"));
            };
            sections.Children.Add(ViewerTheme.Section("Atualizações",
                ViewerTheme.SettingRow(current is null ? "Versão de desenvolvimento" : $"Versão {current}",
                    "Para atualizar, baixe o APK mais novo na página de versões e instale por cima.", releases)));
            Content = new ScrollViewer { Content = sections };
            return;
        }

        // Atualizações: a versão, "Verificar agora" e a chave da beta (como em Ajustes do Manager).
        _check.Click += async (_, _) => await CheckAsync();
        var rows = new List<Control>
        {
            ViewerTheme.SettingRow(current is null ? "Versão de desenvolvimento" : $"Versão {current}", null, _check, _status),
        };
        if (update.Enabled && current is not null)
        {
            var beta = ViewerTheme.Switch(App.Settings.Load(current).BetaUpdates);
            beta.IsCheckedChanged += (_, _) =>
                App.Settings.Save(App.Settings.Load(current) with { BetaUpdates = beta.IsChecked == true });
            rows.Add(ViewerTheme.SettingRow("Receber versões de teste (beta)",
                "Novidades antes, mas podem ter problemas. Ao desligar, você fica nesta versão até sair a próxima estável.", beta));
        }
        else
        {
            _check.IsEnabled = false;
        }
        sections.Children.Add(ViewerTheme.Section("Atualizações", [.. rows]));

        if (DesktopDecks.Startup is { } startup)
        {
            var atLogon = ViewerTheme.Switch(startup.Enabled);
            atLogon.IsCheckedChanged += (_, _) => startup.Enabled = atLogon.IsChecked == true;
            sections.Children.Add(ViewerTheme.Section("Inicialização",
                ViewerTheme.SettingRow("Abrir com o Windows",
                    "Os decks que estavam na tela voltam sozinhos, no mesmo monitor e lugar, sem abrir esta janela.", atLogon)));
        }

        var folder = Path.GetDirectoryName(App.Decks.Path) ?? string.Empty;
        var open = ViewerTheme.Secondary("Abrir pasta");
        open.Click += async (_, _) =>
        {
            if (TopLevel.GetTopLevel(this)?.Launcher is { } launcher && Directory.Exists(folder))
                await launcher.LaunchUriAsync(new Uri(folder));
        };
        sections.Children.Add(ViewerTheme.Section("Ajuda",
            ViewerTheme.SettingRow("Pasta dos decks e ajustes", folder, open)));

        Content = new ScrollViewer { Content = sections };
        Refresh();
    }

    /// <summary>A página apareceu: atualiza o "verificado às".</summary>
    public void Refresh()
    {
        if (_update is null)
            return;
        if (!_update.Enabled)
        {
            _status.Text = "A atualização automática só funciona na versão instalada pelo Setup.";
            return;
        }
        var when = _update.LastChecked is { } at ? $"verificado às {at:HH:mm}" : "ainda não verificado";
        _status.Text = _lastResult is null ? when : $"{_lastResult} · {when}";
    }

    private async Task CheckAsync()
    {
        if (_update is null)
            return;
        _check.IsEnabled = false;
        _status.Text = "Procurando…";
        try
        {
            var result = await _update.CheckNowAsync();
            _lastResult = result.Outcome switch
            {
                UpdateCheckOutcome.UpToDate => "✓ Você está na versão mais nova",
                UpdateCheckOutcome.Found => $"A versão {result.Release?.Version} está disponível: use \"Atualizar\" no alto da janela",
                UpdateCheckOutcome.Failed => $"Não deu para procurar ({result.Error})",
                _ => null,
            };
            _status.Foreground = result.Outcome switch
            {
                UpdateCheckOutcome.UpToDate => ViewerTheme.Good,
                UpdateCheckOutcome.Found => ViewerTheme.Accent,
                UpdateCheckOutcome.Failed => ViewerTheme.Error,
                _ => ViewerTheme.Muted,
            };
        }
        finally
        {
            _check.IsEnabled = true;
            Refresh();
        }
    }
}
