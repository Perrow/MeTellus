using System.Diagnostics;
using System.Security.Cryptography.X509Certificates;
using System.Text;
namespace MeTellus.Core;

public sealed record ApiResult(int Status,string Reason,string Headers,string Body,TimeSpan Duration);
public static class ApiClient
{
    public static Uri Url(EnvironmentDefinition environment,RequestDefinition q)
    {
        if(!environment.Bases.TryGetValue(q.Base,out var baseUrl)) throw new InvalidDataException("Basadress saknas: "+q.Base);
        var baseUri=new Uri(baseUrl.TrimEnd('/')+"/");
        if(Uri.TryCreate(q.Endpoint,UriKind.Absolute,out _) || q.Endpoint.StartsWith("//")) throw new InvalidDataException("Endpoint måste vara relativ till miljön.");
        var result=new Uri(baseUri,q.Endpoint.TrimStart('/'));
        if(result.Scheme!=baseUri.Scheme||result.Authority!=baseUri.Authority) throw new InvalidDataException("Endpoint lämnar miljön.");
        return result;
    }
    public static Dictionary<string,string> Headers(RequestDefinition q,Actor actor)
    {
        var h=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        foreach(var p in q.Headers??[]) h[p.Key]=p.Value;
        foreach(var p in actor.Headers??[]) h[p.Key]=p.Value;
        return h;
    }
    public static async Task<ApiResult> SendAsync(Uri url,string method,Dictionary<string,string> headers,string? body, X509Certificate2? cert,CancellationToken token)
    {
        if(url.Scheme!="https" && url.Scheme!="http") throw new InvalidOperationException("Endast HTTP/HTTPS.");
        if(cert!=null && url.Scheme!="https") throw new InvalidOperationException("Klientcertifikat kräver HTTPS.");
        using var handler=new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false};
        if(cert!=null)
        {
            if(!cert.HasPrivateKey || DateTime.Now<cert.NotBefore || DateTime.Now>cert.NotAfter) throw new InvalidDataException("Certifikatet saknar privat nyckel eller är inte giltigt.");
            handler.ClientCertificates.Add(cert);
        }
        using var client=new HttpClient(handler){Timeout=TimeSpan.FromSeconds(60)};
        using var req=new HttpRequestMessage(new HttpMethod(method),url);
        if(body!=null) req.Content=new StringContent(body,Encoding.UTF8,"application/xml");
        foreach(var (key,value) in headers)
        {
            if(key.Equals("Host",StringComparison.OrdinalIgnoreCase)||key.Equals("Content-Length",StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Header hanteras av HTTP-klienten: "+key);
            if(value.Contains('\r')||value.Contains('\n')) throw new InvalidDataException("Ogiltigt headervärde.");
            if(req.Headers.TryAddWithoutValidation(key,value)) continue;
            if(req.Content==null) throw new InvalidDataException("Content-header kräver body: "+key);
            req.Content.Headers.Remove(key);
            if(!req.Content.Headers.TryAddWithoutValidation(key,value)) throw new InvalidDataException("Ogiltig header: "+key);
        }
        var watch=Stopwatch.StartNew();
        using var response=await client.SendAsync(req,token);
        var text=await response.Content.ReadAsStringAsync(token);
        var head=string.Join("\n",response.Headers.Concat(response.Content.Headers).Select(h=>$"{h.Key}: {string.Join(", ",h.Value)}"));
        return new((int)response.StatusCode,response.ReasonPhrase??"",head,text,watch.Elapsed);
    }
    public static X509Certificate2 LoadCertificate(Workspace workspace,string file,string? password)=>
        X509CertificateLoader.LoadPkcs12FromFile(workspace.CertificatePath(file),password,X509KeyStorageFlags.EphemeralKeySet);
}
