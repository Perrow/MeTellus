using MeTellus.Core;
using System.Text.Json;
using System.Xml.Linq;
using Xunit;
namespace MeTellus.Tests;
public sealed class CoreTests:IDisposable
{
    readonly string path=Path.Combine(Path.GetTempPath(),"metellus-"+Guid.NewGuid());
    Workspace W=>new(path,path);
    Actor A=>new("a","A","t",null,new(){{"X-Actor","a"}},null,new(){{"employees",new("people","actor")}});
    Configuration C=>new(){Sources=new(){{"people",new("persons.csv")}},ActorTypes=[new("t","Type")],Actors=[A],Environments=[new("e","E",new(){{"default","https://localhost/base/"}})],Requests=[new("q","Q","t","POST","a?x=1")]};
    public CoreTests(){Directory.CreateDirectory(path);File.WriteAllText(Path.Combine(path,"persons.csv"),"id;actor;first_name\n001;a;\"Åsa;Test\"\n002;b;Bertil\n003;a;A & B\n");}
    [Fact] public void ConfigRoundTrip(){W.Save(C);var c=W.Load();Assert.Equal("a",c.Actors[0].Id);Assert.Equal("persons.csv",c.Sources["people"].File);}
    [Theory][InlineData("../bad")][InlineData("x/../../bad")]public void RejectTraversal(string p)=>Assert.Throws<InvalidDataException>(()=>W.FilePath(p));
    [Fact] public void InvalidActor(){var c=C;c.Actors.Add(A with{Id="b",Type="missing"});Assert.Throws<InvalidDataException>(()=>W.Save(c));}
    [Fact] public void DuplicateId(){var c=C;c.Actors.Add(A);Assert.Throws<InvalidDataException>(()=>W.Validate(c));}
    [Fact] public void CsvPreservesValues(){var r=new TemplateEngine(W).Rows(C,"people");Assert.Equal("001",r[0]["id"]);Assert.Equal("Åsa;Test",r[0]["first_name"]);}
    [Fact] public void FilterCsv(){var r=new TemplateEngine(W).Rows(C,"people","actor","a");Assert.Equal(2,r.Count);}
    [Fact] public void InvalidColumn()=>Assert.Throws<InvalidDataException>(()=>new TemplateEngine(W).Rows(C,"people","notfound","x"));
    [Fact] public void SharedDataDifferentTemplates(){var t=new TemplateEngine(W);var one=t.Render("{{ p = actor.employees[0] }}<Person><Id>{{ p.id | xml }}</Id></Person>",C,A);var two=t.Render("{{ p = actor.employees[0] }}<Employee id='{{ p.id | xml }}'/>",C,A);Assert.Equal("001",XElement.Parse(one).Element("Id")!.Value);Assert.Equal("001",XElement.Parse(two).Attribute("id")!.Value);}
    [Fact] public void ActorSwitch(){var t=new TemplateEngine(W);var s=t.Render("<Employees>{{ for p in actor.employees }}<P>{{ p.id }}</P>{{ end }}</Employees>",C,A with{Id="b"});Assert.Equal("002",XElement.Parse(s).Element("P")!.Value);}
    [Fact] public void Escape(){var s=new TemplateEngine(W).Render("<Name>{{ actor.employees[1].first_name | xml }}</Name>",C,A);Assert.Equal("A & B",XElement.Parse(s).Value);}
    [Fact] public void Repeat(){var s=new TemplateEngine(W).Render("<List>{{ for i in 1..3 }}<P>{{ i }}</P>{{ end }}</List>",C,A);Assert.Equal(3,XElement.Parse(s).Elements().Count());}
    [Fact] public void Date(){var s=new TemplateEngine(W).Render("{{ relative_date 0 1 0 0 \"yyyy-MM-dd\" }}",C,A,reference:new DateTimeOffset(2026,1,31,0,0,0,TimeSpan.Zero));Assert.Equal("2026-02-28",s);}
    [Fact] public void Seed(){var t=new TemplateEngine(W);string m="{{ person.full_name }} {{ number 1 99 }} {{ guid }}";Assert.Equal(t.Render(m,C,A,123),t.Render(m,C,A,123));}
    [Fact] public void BadTemplate()=>Assert.ThrowsAny<Exception>(()=>new TemplateEngine(W).Render("{{ for }}",C,A));
    [Fact] public void MissingVariable()=>Assert.ThrowsAny<Exception>(()=>new TemplateEngine(W).Render("{{ missing }}",C,A));
    [Fact] public void EmptyPick()=>Assert.ThrowsAny<Exception>(()=>new TemplateEngine(W).Render("{{ pick (where_rows \"people\" \"actor\" \"z\") }}",C,A));
    [Fact] public void TestEmail(){var s=new TemplateEngine(W).Render("{{ email }}",C,A);Assert.EndsWith("@example.invalid",s);}
    [Fact] public void UrlAndQuery()=>Assert.Equal("https://localhost/base/a?x=1",ApiClient.Url(C.Environments[0],C.Requests[0]).AbsoluteUri);
    [Theory][InlineData("https://other.invalid")][InlineData("//other.invalid")]public void RejectAbsoluteUrl(string endpoint)=>Assert.Throws<InvalidDataException>(()=>ApiClient.Url(C.Environments[0],C.Requests[0] with{Endpoint=endpoint}));
    [Fact] public void ActorHeaderWins(){var q=C.Requests[0] with{Headers=new(){{"x-actor","other"},{"Accept","application/xml"}}};Assert.Equal("a",ApiClient.Headers(q,A)["X-Actor"]);}
    [Fact] public void XmlValid()=>Assert.Empty(XmlTools.Validate("<p>Test</p>"));
    [Fact] public void XmlBad()=>Assert.NotEmpty(XmlTools.Validate("<p>"));
    [Fact] public void PreventDtd()=>Assert.NotEmpty(XmlTools.Validate("<!DOCTYPE a [<!ENTITY x SYSTEM 'file:///etc/passwd'>]><a>&x;</a>"));
    [Fact] public void Schema(){File.WriteAllText(W.FilePath("p.xsd"),"""<xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema"><xs:element name="Person"><xs:complexType><xs:sequence><xs:element name="Age" type="xs:int"/></xs:sequence><xs:attribute name="id" type="xs:string" use="required"/></xs:complexType></xs:element></xs:schema>""");var set=XmlTools.LoadSchema(W,"p.xsd");var root=Assert.Single(XmlTools.Roots(set));Assert.Empty(XmlTools.Validate(XmlTools.Skeleton(set,root),set));Assert.NotEmpty(XmlTools.Validate("<Person><Age>bad</Age></Person>",set));Assert.NotEmpty(XmlTools.Validate("<Unknown/>",set));}
    [Fact] public void SchemaInclude(){File.WriteAllText(W.FilePath("included.xsd"),"""<xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema"><xs:element name="A" type="xs:string"/></xs:schema>""");File.WriteAllText(W.FilePath("main.xsd"),"""<xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema"><xs:include schemaLocation="included.xsd"/></xs:schema>""");Assert.Single(XmlTools.Roots(XmlTools.LoadSchema(W,"main.xsd")));}
    [Fact] public void SyntheticOrgChecksums(){var r=new Random(42);for(int i=0;i<100;i++){var n=TestIdentifiers.SyntheticOrganization(r);Assert.True(TestIdentifiers.ValidChecksum(n));Assert.True(n[2]>='2');}}
    [Fact] public void SameOrganizationDifferentFormats(){var t=new TemplateEngine(W);var m="{{ o = organization }}<Org>{{ o.name | xml }}</Org>";Assert.Equal(t.Render(m,C,A,321),t.Render(m,C,A,321));}
    public void Dispose()=>Directory.Delete(path,true);
}
