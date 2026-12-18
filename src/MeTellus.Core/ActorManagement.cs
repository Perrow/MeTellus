using System.Text.Json;
using System.Text.RegularExpressions;

namespace MeTellus.Core;

/// <summary>Edits a workspace snapshot; no changes reach disk until validation succeeds.</summary>
public sealed class ActorManagement
{
    readonly Workspace workspace;
    string snapshot;
    public Configuration Configuration { get; private set; }

    public ActorManagement(Workspace workspace)
    {
        this.workspace=workspace;
        snapshot=File.ReadAllText(workspace.FilePath("metellus.json"));
        Configuration=Parse(snapshot);
    }

    Configuration Parse(string json)
    {
        var config=JsonSerializer.Deserialize<Configuration>(json,Workspace.Json)
            ?? throw new InvalidDataException("Tom konfiguration.");
        workspace.Validate(config);
        return config;
    }

    void Change(Action<Configuration> change)
    {
        var file=workspace.FilePath("metellus.json");
        if(File.ReadAllText(file)!=snapshot)
            throw new InvalidOperationException("Konfigurationen har ändrats på disk. Stäng hanteringen och läs in arbetsytan på nytt.");
        var copy=Parse(snapshot);
        change(copy);
        workspace.Save(copy);
        snapshot=File.ReadAllText(file);
        Configuration=copy;
    }

    static string Required(string? value,string field)
    {
        var s=value?.Trim()??"";
        if(s.Length==0) throw new InvalidDataException(field+" måste anges.");
        return s;
    }

    public void SaveType(string? originalId,string id,string name)
    {
        id=Required(id,"ID"); name=Required(name,"Namn");
        Change(c=>
        {
            if(originalId!=null && originalId!=id) throw new InvalidDataException("ID kan inte ändras på en befintlig aktörstyp.");
            if(c.ActorTypes.Any(t=>t.Id==id&&t.Id!=originalId)) throw new InvalidDataException("Aktörstypens ID finns redan.");
            if(c.ActorTypes.Any(t=>t.Id!=originalId&&string.Equals(t.Name,name,StringComparison.OrdinalIgnoreCase)))
                throw new InvalidDataException("Aktörstypens namn finns redan.");
            if(originalId==null)c.ActorTypes.Add(new(id,name));
            else
            {
                var index=c.ActorTypes.FindIndex(t=>t.Id==originalId);
                if(index<0) throw new InvalidDataException("Aktörstypen finns inte längre.");
                c.ActorTypes[index]=new(id,name);
            }
        });
    }

    public void DeleteType(string id)=>Change(c=>
    {
        if(c.Actors.Any(a=>a.Type==id)||c.Requests.Any(r=>r.ActorType==id))
            throw new InvalidDataException("Aktörstypen används av aktörer eller anrop. Flytta eller ta bort kopplingarna först.");
        if(c.ActorTypes.RemoveAll(t=>t.Id==id)==0)throw new InvalidDataException("Aktörstypen finns inte.");
    });

    public void SaveActor(string? originalId,Actor actor)
    {
        var id=Required(actor.Id,"ID"); var name=Required(actor.Name,"Namn");
        actor=actor with{Id=id,Name=name,Type=Required(actor.Type,"Aktörstyp"),Certificate=string.IsNullOrWhiteSpace(actor.Certificate)?null:actor.Certificate.Trim()};
        if(originalId!=null&&id!=originalId)throw new InvalidDataException("ID kan inte ändras på en befintlig aktör.");
        ValidateSettings(actor);
        Change(c=>
        {
            if(c.Actors.Any(a=>a.Id==id&&a.Id!=originalId))throw new InvalidDataException("Aktörens ID finns redan.");
            if(c.Actors.Any(a=>a.Id!=originalId&&a.Type==actor.Type&&string.Equals(a.Name,name,StringComparison.OrdinalIgnoreCase)))
                throw new InvalidDataException("Aktörens namn finns redan inom typen.");
            if(originalId==null)c.Actors.Add(actor);
            else
            {
                var index=c.Actors.FindIndex(a=>a.Id==originalId);
                if(index<0)throw new InvalidDataException("Aktören finns inte längre.");
                c.Actors[index]=actor;
            }
        });
    }

    public void DeleteActor(string id)=>Change(c=>
    {
        if(c.Actors.RemoveAll(a=>a.Id==id)==0)throw new InvalidDataException("Aktören finns inte.");
    });

    void ValidateSettings(Actor actor)
    {
        if(actor.Certificate is {} file)
        {
            workspace.CertificatePath(file);
            var extension=Path.GetExtension(file);
            if(!extension.Equals(".pfx",StringComparison.OrdinalIgnoreCase)&&!extension.Equals(".p12",StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Välj ett PFX- eller P12-certifikat.");
        }
        var headerNames=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var (key,value) in actor.Headers??[])
        {
            if(!Regex.IsMatch(key,@"\A[!#$%&'*+.^_`|~0-9A-Za-z-]+\z")||key.Equals("Host",StringComparison.OrdinalIgnoreCase)||key.Equals("Content-Length",StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Ogiltigt eller reserverat headernamn: "+key);
            if(!headerNames.Add(key))throw new InvalidDataException("Dubblerad header: "+key);
            if(value==null||value.Any(ch=>ch=='\r'||ch=='\n'||ch=='\0'))throw new InvalidDataException("Ogiltigt headervärde för "+key);
        }
        var fields=new HashSet<string>(StringComparer.Ordinal){"id","name"};
        foreach(var name in (actor.Data??[]).Keys)
            if(string.IsNullOrWhiteSpace(name)||!fields.Add(name))throw new InvalidDataException("Ogiltigt, reserverat eller dubblerat datafält: "+name);
        foreach(var (name,binding) in actor.Sources??[])
        {
            if(string.IsNullOrWhiteSpace(name)||!fields.Add(name))throw new InvalidDataException("Ogiltigt, reserverat eller dubblerat datakällnamn: "+name);
            if(string.IsNullOrWhiteSpace(binding.Source))throw new InvalidDataException("Välj datakälla för "+name);
            if(string.IsNullOrWhiteSpace(binding.FilterColumn)&&binding.FilterValue!=null)
                throw new InvalidDataException("Filtervärde kräver en filterkolumn: "+name);
        }
    }
}
