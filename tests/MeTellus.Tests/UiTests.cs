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

public sealed class ActorUiTests
{
    static Avalonia.Controls.TextBox Field(Avalonia.Controls.Window window,string watermark)=>
        Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(window).OfType<Avalonia.Controls.TextBox>().Single(x=>x.Watermark==watermark);
    static void Click(Avalonia.Controls.Window window,string content)
    {
        var button=Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(window).OfType<Avalonia.Controls.Button>().First(x=>Equals(x.Content,content));
        button.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
    }
    [AvaloniaFact] public async Task EditTypeAndActorThroughForms()
    {
        using var fixture=new ActorManagementTests();
        var manager=new MeTellus.Core.ActorManagement(fixture.Workspace);
        var owner=new ActorManagementWindow(fixture.Workspace);owner.Show();
        try
        {
            var type=new ActorTypeForm(manager,null);var typeTask=type.ShowDialog<bool>(owner);
            Field(type,"Stabilt ID").Text="agency";Field(type,"Visningsnamn").Text="Myndighet";
            Click(type,"Spara");Assert.True(await typeTask);
            var actor=new ActorForm(fixture.Workspace,manager,null,"agency");var actorTask=actor.ShowDialog<bool>(owner);
            Field(actor,"Stabilt ID").Text="test-agency";Field(actor,"Visningsnamn").Text="Testmyndighet";
            Field(actor,"Relativ sökväg till .pfx eller .p12").Text="agency.p12";
            var tabs=Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(actor).OfType<Avalonia.Controls.TabControl>().Single();
            tabs.SelectedIndex=1;Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            Click(actor,"Lägg till header");Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            Field(actor,"Headernamn").Text="X-Agency";Field(actor,"Värde").Text="test";
            tabs.SelectedIndex=2;Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            Click(actor,"Lägg till datafält");Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            Field(actor,"Fältnamn").Text="region";Field(actor,"Värde").Text="Uppsala";
            tabs.SelectedIndex=3;Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            Click(actor,"Lägg till CSV-bindning");Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            Field(actor,"Mallnamn (t.ex. employees)").Text="employees";
            Field(actor,"Filterkolumn (valfri)").Text="actor";
            Click(actor,"Spara aktör");Assert.True(await actorTask);
            var saved=fixture.Workspace.Load().Actors.Single(a=>a.Id=="test-agency");
            Assert.Equal("agency",saved.Type);Assert.Equal("agency.p12",saved.Certificate);
            Assert.Equal("test",saved.Headers!["X-Agency"]);Assert.Equal("Uppsala",saved.Data!["region"].GetString());
            Assert.Equal("people",saved.Sources!["employees"].Source);Assert.Equal("actor",saved.Sources["employees"].FilterColumn);
            Assert.Null(saved.Sources["employees"].FilterValue);
        }
        finally{owner.Close();}
    }
}
