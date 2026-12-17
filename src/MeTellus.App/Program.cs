using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Themes.Fluent;
namespace MeTellus.App;
public static class Program
{
    [STAThread] public static void Main(string[] args)=>Build().StartWithClassicDesktopLifetime(args);
    public static AppBuilder Build()=>AppBuilder.Configure<App>().UsePlatformDetect().LogToTrace();
}
public sealed class App:Application
{
    public override void Initialize()
    {
        Styles.Add(new FluentTheme());
        Styles.Add(new Avalonia.Markup.Xaml.Styling.StyleInclude(new Uri("avares://MeTellus.App/")){Source=new Uri("avares://AvaloniaEdit/Themes/Fluent/AvaloniaEdit.xaml")});
    }
    public override void OnFrameworkInitializationCompleted()
    {
        if(ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)desktop.MainWindow=new MainWindow();
        base.OnFrameworkInitializationCompleted();
    }
}
