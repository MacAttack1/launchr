using Avalonia;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Styling;
using Avalonia.Themes.Simple;
namespace Vela.Launcher.UI;

public class VelaApp : Application
{
    public override void Initialize()
    {
        RequestedThemeVariant = ThemeVariant.Dark;
        Styles.Add(new SimpleTheme());
        Styles.Add(new StyleInclude(new Uri("avares://Vela.Launcher.UI/")) { Source = new Uri("avares://Vela.Launcher.UI/Theme.axaml") });
    }
}
