using Avalonia;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using MeTellus.App;
using Xunit;
[assembly: AvaloniaTestApplication(typeof(MeTellus.Tests.UiApp))]
namespace MeTellus.Tests;
public static class UiApp
{
    public static AppBuilder BuildAvaloniaApp()=>AppBuilder.Configure<MeTellus.App.App>().UseHeadless(new AvaloniaHeadlessPlatformOptions());
}
public class UiTests
{
    [AvaloniaFact] public void WindowConstructs()
    {
        var window=new MainWindow(false);
        Assert.Equal("MeTellus – API-verktyg",window.Title);
        Assert.NotNull(window.Content);
        window.Show();
        window.Close();
    }
}
