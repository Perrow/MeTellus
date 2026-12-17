using System.Text.Json;
using System.Text.Json.Serialization;

namespace MeTellus.Core;

public sealed record EnvironmentDefinition(string Id, string Name, Dictionary<string,string> Bases);
public sealed record ActorType(string Id, string Name);
public sealed record Actor(string Id, string Name, string Type, string? Certificate, Dictionary<string,string>? Headers, Dictionary<string,JsonElement>? Data, Dictionary<string,DataBinding>? Sources);
public sealed record DataBinding(string Source, string? FilterColumn = null, string? FilterValue = null);
public sealed record DataSource(string File, string Delimiter = ";");
public sealed record RequestDefinition(string Id, string Name, string ActorType, string Method, string Endpoint, string Base = "default", Dictionary<string,string>? Headers = null, string? Body = null, string? Template = null, string? Schema = null);
public sealed class Configuration
{
    public List<EnvironmentDefinition> Environments {get;set;} = [];
    public List<ActorType> ActorTypes {get;set;} = [];
    public List<Actor> Actors {get;set;} = [];
    public List<RequestDefinition> Requests {get;set;} = [];
    public Dictionary<string,DataSource> Sources {get;set;} = new(StringComparer.Ordinal);
}
public sealed class Workspace(string root, string certificates)
{
    public string Root {get;} = Path.GetFullPath(root);
    public string Certificates {get;} = Path.GetFullPath(certificates);
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web){WriteIndented=true};
    public static string Within(string root,string relative)
    {
        if(string.IsNullOrWhiteSpace(relative) || Path.IsPathRooted(relative)) throw new InvalidDataException("Relativ filsökväg krävs.");
        var full=Path.GetFullPath(Path.Combine(root,relative));
        var rel=Path.GetRelativePath(root,full);
        if(rel==".." || rel.StartsWith(".."+Path.DirectorySeparatorChar) || Path.IsPathRooted(rel)) throw new InvalidDataException("Sökvägen ligger utanför katalogen.");
        // Do not follow symbolic links into files outside a configured workspace.
        var current=Path.GetFullPath(root);
        foreach(var part in rel.Split(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar))
        {
            current=Path.Combine(current,part);
            if((File.Exists(current)||Directory.Exists(current)) && File.GetAttributes(current).HasFlag(FileAttributes.ReparsePoint))
                throw new InvalidDataException("Symboliska länkar stöds inte i konfigurationen.");
        }
        return full;
    }
    public string FilePath(string name)=>Within(Root,name);
    public string CertificatePath(string name)=>Within(Certificates,name);
    public Configuration Load()
    {
        var config=JsonSerializer.Deserialize<Configuration>(File.ReadAllText(FilePath("metellus.json")),Json) ?? throw new InvalidDataException("Tom konfiguration.");
        Validate(config); return config;
    }
    public void Save(Configuration config)
    {
        Validate(config);
        var path=FilePath("metellus.json"); var temp=path+".tmp";
        File.WriteAllText(temp,JsonSerializer.Serialize(config,Json)); File.Move(temp,path,true);
    }
    static void Distinct(IEnumerable<string> ids,string field)
    {
        var set=new HashSet<string>(StringComparer.Ordinal);
        foreach(var id in ids) if(string.IsNullOrWhiteSpace(id)||!set.Add(id)) throw new InvalidDataException($"Ogiltigt/dubblerat ID: {field} {id}");
    }
    public void Validate(Configuration c)
    {
        Distinct(c.Environments.Select(x=>x.Id),"miljö");
        Distinct(c.ActorTypes.Select(x=>x.Id),"aktörstyp");
        Distinct(c.Actors.Select(x=>x.Id),"aktör");
        Distinct(c.Requests.Select(x=>x.Id),"anrop");
        foreach(var e in c.Environments) foreach(var b in e.Bases.Values)
            if(!Uri.TryCreate(b,UriKind.Absolute,out var uri) || uri.Scheme!="https" && uri.Scheme!="http") throw new InvalidDataException($"Ogiltig basadress: {e.Name}");
        foreach(var a in c.Actors)
        {
            if(!c.ActorTypes.Any(x=>x.Id==a.Type)) throw new InvalidDataException($"Okänd aktörstyp: {a.Type}");
            if(a.Certificate is not null) CertificatePath(a.Certificate);
            foreach(var s in (a.Sources??[]).Values)
                if(!c.Sources.ContainsKey(s.Source)) throw new InvalidDataException($"Okänd CSV-källa: {s.Source}");
        }
        foreach(var q in c.Requests)
        {
            if(!c.ActorTypes.Any(x=>x.Id==q.ActorType)) throw new InvalidDataException($"Okänd aktörstyp: {q.ActorType}");
            if(q.Template is not null) FilePath(q.Template);
            if(q.Schema is not null) FilePath(q.Schema);
        }
        foreach(var s in c.Sources.Values)
        {
            FilePath(s.File);
            if(s.Delimiter is not ("," or ";")) throw new InvalidDataException("CSV-avgränsare måste vara , eller ;");
        }
    }
}
