using System.Xml;
using System.Xml.Linq;
using System.Xml.Schema;
using System.Text;
using System.Net;
namespace MeTellus.Core;

public static class XmlTools
{
    static XmlReaderSettings Safe()=>new(){DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=20_000_000};
    public static string Format(string xml)
    {using var r=XmlReader.Create(new StringReader(xml),Safe());return XDocument.Load(r).ToString();}
    public static List<string> Validate(string xml,XmlSchemaSet? schemas=null)
    {
        var issues=new List<string>();var settings=Safe();
        if(schemas!=null){settings.Schemas=schemas;settings.ValidationType=ValidationType.Schema;settings.ValidationFlags |= XmlSchemaValidationFlags.ReportValidationWarnings;settings.ValidationEventHandler+=(_,e)=>issues.Add($"{e.Exception.LineNumber}:{e.Exception.LinePosition}: {e.Message}");}
        try{using var reader=XmlReader.Create(new StringReader(xml),settings);while(reader.Read()){}}
        catch(XmlException e){issues.Add($"{e.LineNumber}:{e.LinePosition}: {e.Message}");}
        return issues;
    }
    public static XmlSchemaSet LoadSchema(Workspace w,string schema)
    {
        var set=new XmlSchemaSet{XmlResolver=new LocalSchemaResolver(w)};
        using var r=XmlReader.Create(w.FilePath(schema),Safe());set.Add(null,r);set.Compile();return set;
    }
    sealed class LocalSchemaResolver(Workspace w):XmlResolver
    {
        public override ICredentials? Credentials{set{}}
        public override object GetEntity(Uri absoluteUri,string? role,Type? ofObjectToReturn)
        {
            if(!absoluteUri.IsFile) throw new XmlException("Endast lokala XSD-referenser tillåts.");
            return File.OpenRead(w.FilePath(Path.GetRelativePath(w.Root,absoluteUri.LocalPath)));
        }
    }
    public static IReadOnlyList<XmlQualifiedName> Roots(XmlSchemaSet set)=>set.GlobalElements.Names.Cast<XmlQualifiedName>().OrderBy(x=>x.ToString()).ToList();
    public static string Skeleton(XmlSchemaSet set,XmlQualifiedName root)
    {
        if(set.GlobalElements[root] is not XmlSchemaElement e) throw new InvalidDataException("Okänt rotelement.");
        return Element(e,0).ToString();
    }
    static XElement Element(XmlSchemaElement e,int depth)
    {
        if(depth>12) return new XElement(XName.Get(e.QualifiedName.Name,e.QualifiedName.Namespace),new XComment(" Rekursiv struktur – komplettera manuellt "));
        var name=e.QualifiedName;
        var el=new XElement(XName.Get(name.Name,name.Namespace));
        if(e.ElementSchemaType is XmlSchemaComplexType ct)
        {
            foreach(XmlSchemaAttribute a in ct.AttributeUses.Values)
                if(a.Use==XmlSchemaUse.Required) el.SetAttributeValue(XName.Get(a.QualifiedName.Name,a.QualifiedName.Namespace),a.FixedValue??a.DefaultValue??Example(a.AttributeSchemaType));
            AddParticle(el,ct.ContentTypeParticle,depth+1);
            if(ct.ContentType==XmlSchemaContentType.TextOnly) el.Value=Example(ct);
        }
        else el.Value=e.FixedValue??e.DefaultValue??Example(e.ElementSchemaType);
        return el;
    }
    static void AddParticle(XElement el,XmlSchemaParticle p,int depth)
    {
        if(p.MinOccurs==0)return;
        if(p.MinOccurs>20){el.Add(new XComment(" Många obligatoriska element – komplettera "));}
        for(var i=0;i<Math.Min(p.MinOccurs,20);i++)
        {
            switch(p)
            {
                case XmlSchemaElement e:el.Add(Element(e,depth));break;
                case XmlSchemaChoice c: if(c.Items.OfType<XmlSchemaParticle>().FirstOrDefault() is {} first) AddParticle(el,first,depth);break;
                case XmlSchemaGroupBase g:foreach(var child in g.Items.OfType<XmlSchemaParticle>())AddParticle(el,child,depth);break;
                case XmlSchemaAny:el.Add(new XComment(" Valfritt XML-element enligt xs:any "));break;
            }
        }
    }
    static string Example(XmlSchemaType? type)
    {
        if(type is XmlSchemaSimpleType{Content:XmlSchemaSimpleTypeRestriction restriction})
            if(restriction.Facets.OfType<XmlSchemaEnumerationFacet>().FirstOrDefault()?.Value is {} value)return value;
        return type?.Datatype?.TypeCode switch
        {XmlTypeCode.Boolean=>"false",XmlTypeCode.Date=>"2026-01-01",XmlTypeCode.DateTime=>"2026-01-01T00:00:00Z",XmlTypeCode.Time=>"00:00:00",XmlTypeCode.Decimal or XmlTypeCode.Integer or XmlTypeCode.Int or XmlTypeCode.Long or XmlTypeCode.Double or XmlTypeCode.Float=>"0",XmlTypeCode.PositiveInteger=>"1",_=>"exempel"};
    }
}
