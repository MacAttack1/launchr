using Avalonia;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Styling;
using Avalonia.Themes.Simple;
namespace Nightglass.Launcher.UI;

public class NightglassApp : Application
{
    public override void Initialize()
    {
        RequestedThemeVariant = ThemeVariant.Dark;
        Styles.Add(new SimpleTheme());
        Styles.Add(new StyleInclude(new Uri("avares://Nightglass.Launcher.UI/")) { Source = new Uri("avares://Nightglass.Launcher.UI/Theme.axaml") });
        Controls.Sky.Use(Core.Themes.BuiltInThemes.Colours[0]); // until the settings are read
    }
}
