using MeTellus.Core;
using System.Text.Json;
using Xunit;

namespace MeTellus.Tests;

public sealed class ActorManagementTests:IDisposable
{
    readonly string path=Path.Combine(Path.GetTempPath(),"metellus-actors-"+Guid.NewGuid());
    public Workspace Workspace {get;}
    public ActorManagementTests()
    {
        Directory.CreateDirectory(path);Workspace=new(path,path);
        File.WriteAllText(Workspace.FilePath("employees.csv"),"id;actor;name\n001;a;Anna\n002;b;Erik\n");
        Workspace.Save(new Configuration
        {
            ActorTypes=[new("company","Företag"),new("empty","Tom typ"),new("request-only","Anropstyp")],
            Actors=[new("a","Aktör A","company",null,null,null,null),new("b","Aktör B","company",null,null,null,null)],
            Requests=[new("r","Skapa","company","POST","person"),new("r2","Status","request-only","GET","health")],
            Sources=new(){{"people",new("employees.csv")}}
        });
    }
    ActorManagement M=>new(Workspace);
    [Fact] public void CreateAndRenameTypePreservesReferences()
    {
        var m=M;m.SaveType(null,"agency","Myndighet");m.SaveType("company","company","Bolag");
        var c=Workspace.Load();Assert.Contains(c.ActorTypes,t=>t.Id=="agency"&&t.Name=="Myndighet");
        Assert.Contains(c.ActorTypes,t=>t.Id=="company"&&t.Name=="Bolag");
        Assert.All(c.Actors,a=>Assert.Equal("company",a.Type));Assert.Equal("company",c.Requests[0].ActorType);
    }
    [Theory][InlineData("company")][InlineData("request-only")]
    public void DeleteReferencedTypeBlocked(string id)
    {
        var m=M;var saved=File.ReadAllText(Workspace.FilePath("metellus.json"));
        Assert.Throws<InvalidDataException>(()=>m.DeleteType(id));Assert.Equal(saved,File.ReadAllText(Workspace.FilePath("metellus.json")));
    }
    [Fact] public void EmptyTypeCanBeDeleted(){var m=M;m.DeleteType("empty");Assert.DoesNotContain(Workspace.Load().ActorTypes,t=>t.Id=="empty");}
    [Fact] public void StableTypeId(){var m=M;Assert.Throws<InvalidDataException>(()=>m.SaveType("company","new","Bolag"));}
    [Theory][InlineData("company","Another")][InlineData("new","företag")][InlineData("","Namn")][InlineData("new"," ")]
    public void InvalidType(string id,string name){var m=M;Assert.Throws<InvalidDataException>(()=>m.SaveType(null,id,name));}
    [Fact] public void CreateMoveAndDeleteActor()
    {
        var m=M;var a=new Actor("c","C","company",null,null,null,null);
        m.SaveActor(null,a);m.SaveActor("c",a with{Name="C ny",Type="empty"});
        Assert.Contains(Workspace.Load().Actors,x=>x.Id=="c"&&x.Name=="C ny"&&x.Type=="empty");
        m.DeleteActor("c");var c=Workspace.Load();Assert.Equal(2,c.Actors.Count);Assert.Equal(2,c.Requests.Count);
    }
    [Fact] public void ActorIdImmutableAndDuplicateBlocked()
    {
        var m=M;var a=m.Configuration.Actors[0];
        Assert.Throws<InvalidDataException>(()=>m.SaveActor("a",a with{Id="c"}));
        Assert.Throws<InvalidDataException>(()=>m.SaveActor(null,a));
        Assert.Throws<InvalidDataException>(()=>m.SaveActor("a",a with{Name="Aktör B"}));
        Assert.Throws<InvalidDataException>(()=>m.SaveActor("a",a with{Type="missing"}));
        Assert.Equal("Aktör A",Workspace.Load().Actors[0].Name);
    }
    [Fact] public void SettingsPersistAndAffectTemplatesAndHeaders()
    {
        var m=M;var a=m.Configuration.Actors[0] with{
            Certificate="relative/test.pfx",Headers=new(){{"X-Actor","edited"}},
            Data=new(){{"region",JsonSerializer.SerializeToElement("Uppsala")},{"numbers",JsonSerializer.SerializeToElement(new[]{1,2})}},
            Sources=new(){{"employees",new("people","actor")}}};
        m.SaveActor("a",a);var c=Workspace.Load();var actor=c.Actors[0];
        Assert.Equal("relative/test.pfx",actor.Certificate);Assert.Equal("edited",ApiClient.Headers(c.Requests[0],actor)["X-Actor"]);
        Assert.Equal("Uppsala 001 2",new TemplateEngine(Workspace).Render("{{ actor.region }} {{ actor.employees[0].id }} {{ actor.numbers[1] }}",c,actor));
        m.SaveActor("a",actor with{Certificate=null,Headers=null,Data=null,Sources=null});
        var updated=Workspace.Load().Actors[0];Assert.Null(updated.Certificate);Assert.Null(updated.Headers);Assert.Null(updated.Data);Assert.Null(updated.Sources);
    }
    [Theory][InlineData("../bad.pfx")][InlineData("file.txt")]
    public void RejectInvalidCertificate(string file){var m=M;Assert.Throws<InvalidDataException>(()=>m.SaveActor("a",m.Configuration.Actors[0] with{Certificate=file}));}
    [Theory][InlineData("invalid header","ok")][InlineData("Content-Length","3")][InlineData("X-Header","one\r\ntwo")]
    public void RejectInvalidHeader(string name,string value){var m=M;Assert.Throws<InvalidDataException>(()=>m.SaveActor("a",m.Configuration.Actors[0] with{Headers=new(){{name,value}}}));}
    [Fact] public void RejectCaseInsensitiveHeaderDuplicate()
    {
        var m=M;Assert.Throws<InvalidDataException>(()=>m.SaveActor("a",m.Configuration.Actors[0] with{Headers=new(){{"X-Test","one"},{"x-test","two"}}}));
    }
    [Fact] public void RejectInvalidBindings()
    {
        var m=M;var a=m.Configuration.Actors[0];
        Assert.Throws<InvalidDataException>(()=>m.SaveActor("a",a with{Sources=new(){{"employees",new("missing")}}}));
        Assert.Throws<InvalidDataException>(()=>m.SaveActor("a",a with{Sources=new(){{"employees",new("people",null,"a")}}}));
        Assert.Throws<InvalidDataException>(()=>m.SaveActor("a",a with{Data=new(){{"employees",JsonSerializer.SerializeToElement(1)}},Sources=new(){{"employees",new("people")}}}));
        Assert.Throws<InvalidDataException>(()=>m.SaveActor("a",a with{Data=new(){{"id",JsonSerializer.SerializeToElement("bad")}}}));
    }
    [Fact] public void ExplicitFilterValueIsPreserved()
    {
        var m=M;var a=m.Configuration.Actors[0] with{Sources=new(){{"employees",new("people","actor","b")}}};
        m.SaveActor("a",a);var c=Workspace.Load();Assert.Equal("002",new TemplateEngine(Workspace).Render("{{ actor.employees[0].id }}",c,c.Actors[0]));
    }
    [Fact] public void RejectExternalChangeInsteadOfOverwriting()
    {
        var m=M;var other=M;other.SaveType(null,"new","New");
        Assert.Throws<InvalidOperationException>(()=>m.DeleteActor("a"));
        Assert.Contains(Workspace.Load().ActorTypes,t=>t.Id=="new");Assert.Equal(2,Workspace.Load().Actors.Count);
    }
    public void Dispose()=>Directory.Delete(path,true);
}
