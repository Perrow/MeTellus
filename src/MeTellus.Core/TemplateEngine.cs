using System.Globalization;
using System.Text.Json;
using System.Xml;
using Bogus;
using CsvHelper;
using CsvHelper.Configuration;
using Scriban;
using Scriban.Runtime;
using System.Security;

namespace MeTellus.Core;

public sealed class TemplateEngine(Workspace workspace)
{
    public List<ScriptObject> Rows(Configuration config,string name,string? field=null,string? value=null)
    {
        if(!config.Sources.TryGetValue(name,out var source)) throw new InvalidDataException($"Okänd datakälla: {name}");
        using var reader=new StreamReader(workspace.FilePath(source.File));
        using var csv=new CsvReader(reader,new CsvConfiguration(CultureInfo.InvariantCulture){Delimiter=source.Delimiter,DetectColumnCountChanges=true});
        if(!csv.Read()) throw new InvalidDataException("CSV saknar rubrikrad: "+name);
        csv.ReadHeader();
        var headers=csv.HeaderRecord??throw new InvalidDataException("CSV saknar rubrikrad");
        if(headers.Any(string.IsNullOrWhiteSpace)||headers.Distinct().Count()!=headers.Length) throw new InvalidDataException("Ogiltiga CSV-rubriker.");
        if(field!=null && !headers.Contains(field)) throw new InvalidDataException("Okänd CSV-kolumn: "+field);
        var rows=new List<ScriptObject>();
        while(csv.Read())
        {
            var row=new ScriptObject();
            for(var i=0;i<headers.Length;i++) row.Add(headers[i],csv.GetField(i)??"");
            if(field==null || Equals(row[field],value)) rows.Add(row);
        }
        return rows;
    }
    static object? ConvertJson(JsonElement v)=>v.ValueKind switch
    {
        JsonValueKind.Object=>FromDictionary(v.EnumerateObject().Select(p=>KeyValuePair.Create(p.Name,p.Value))),
        JsonValueKind.Array=>new ScriptArray(v.EnumerateArray().Select(ConvertJson)),
        JsonValueKind.String=>v.GetString(),JsonValueKind.Number=>v.TryGetInt64(out var n)?(object)n:v.GetDouble(),
        JsonValueKind.True=>true,JsonValueKind.False=>false,_=>null
    };
    static ScriptObject FromDictionary(IEnumerable<KeyValuePair<string,JsonElement>> values)
    {
        var o=new ScriptObject(); foreach(var p in values) o.Add(p.Key,ConvertJson(p.Value));return o;
    }
    public string Render(string source,Configuration config,Actor actor,int? seed=null,DateTimeOffset? reference=null)
    {
        var random=new Random(seed??Random.Shared.Next());
        var faker=new Faker("sv"){Random=new Randomizer(random.Next())};
        var now=reference??DateTimeOffset.Now;
        var template=Template.Parse(source);
        if(template.HasErrors) throw new InvalidDataException(string.Join("\n",template.Messages));
        var globals=new ScriptObject();
        var a=FromDictionary(actor.Data??[]);
        a.SetValue("id",actor.Id,true); a.SetValue("name",actor.Name,true);
        foreach(var (name,binding) in actor.Sources??[])
            a.SetValue(name,new ScriptArray(Rows(config,binding.Source,binding.FilterColumn,binding.FilterValue??actor.Id)),true);
        globals.Add("actor",a);
        globals.Import("rows",new Func<string,ScriptArray>(name=>new ScriptArray(Rows(config,name))));
        globals.Import("where_rows",new Func<string,string,string,ScriptArray>((name,field,value)=>new ScriptArray(Rows(config,name,field,value))));
        globals.Import("pick",new Func<ScriptArray,object?>(list=>list.Count==0?throw new InvalidDataException("Kan inte välja ur tom lista."):list[random.Next(list.Count)]));
        globals.Import("number",new Func<int,int,int>((min,max)=>random.Next(min,checked(max+1))));
        globals.Import("text",new Func<int,string>(n=>n is <0 or >10000?throw new ArgumentOutOfRangeException(nameof(n)):new string(Enumerable.Range(0,n).Select(_=>"abcdefghijklmnopqrstuvwxyz"[random.Next(26)]).ToArray())));
        globals.Import("guid",new Func<string>(()=>{var b=new byte[16];random.NextBytes(b);return new Guid(b).ToString();}));
        globals.Import("first_name",new Func<string>(()=>faker.Name.FirstName()));
        globals.Import("last_name",new Func<string>(()=>faker.Name.LastName()));
        globals.Import("company",new Func<string>(()=>faker.Company.CompanyName()));
        globals.Import("street",new Func<string>(()=>faker.Address.StreetAddress()));
        globals.Import("postcode",new Func<string>(()=>faker.Address.ZipCode()));
        globals.Import("city",new Func<string>(()=>faker.Address.City()));
        globals.Import("email",new Func<string>(()=>$"test{random.Next(10000000)}@example.invalid"));
        globals.Import("person",new Func<ScriptObject>(()=>
        {
            var o=new ScriptObject(); string first=faker.Name.FirstName(),last=faker.Name.LastName();
            o.Add("first_name",first); o.Add("last_name",last);o.Add("full_name",$"{first} {last}");o.Add("street",faker.Address.StreetAddress());o.Add("postcode",faker.Address.ZipCode());o.Add("city",faker.Address.City());o.Add("email",$"test{random.Next(10000000)}@example.invalid");return o;
        }));
        globals.Import("relative_date",new Func<int,int,int,int,string,string>((years,months,days,hours,format)=>now.AddYears(years).AddMonths(months).AddDays(days).AddHours(hours).ToString(format,CultureInfo.InvariantCulture)));
        globals.Import("test_id",new Func<string,string,string>((name,column)=>
        {
            var rows=Rows(config,name); if(rows.Count==0||!rows[0].ContainsKey(column)) throw new InvalidDataException("Tom eller ogiltig testnummerkälla.");
            return rows[random.Next(rows.Count)][column]?.ToString()??"";
        }));
        globals.Import("test_personnummer",new Func<string,string,string,string>((name,column,format)=>
        {
            var rows=Rows(config,name);if(rows.Count==0||!rows[0].ContainsKey(column))throw new InvalidDataException("Tom eller ogiltig testnummerkälla.");
            return TestIdentifiers.FormatPerson(rows[random.Next(rows.Count)][column]?.ToString()??"",format);
        }));
        globals.Import("synthetic_orgnr",new Func<string>(()=>TestIdentifiers.SyntheticOrganization(random)));
        globals.Import("organization",new Func<ScriptObject>(()=>
        {
            var o=new ScriptObject();o.Add("name",faker.Company.CompanyName());o.Add("street",faker.Address.StreetAddress());o.Add("postcode",faker.Address.ZipCode());o.Add("city",faker.Address.City());o.Add("email",$"test{random.Next(10000000)}@example.invalid");return o;
        }));
        globals.Import("xml",new Func<object?,string>(value=>SecurityElement.Escape(System.Convert.ToString(value,CultureInfo.InvariantCulture))??""));
        var ctx=new TemplateContext{StrictVariables=true,LoopLimit=10000,RecursiveLimit=50};
        ctx.PushGlobal(globals);
        // No CLR objects or service instances are exposed; only controlled functions and script values.
        return template.Render(ctx);
    }
}
