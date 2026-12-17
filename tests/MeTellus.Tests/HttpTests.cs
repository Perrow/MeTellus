using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using MeTellus.Core;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Server.Kestrel.Https;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace MeTellus.Tests;
public class HttpTests
{
    [Fact] public async Task PostAndGet()
    {
        var builder=WebApplication.CreateBuilder();builder.WebHost.ConfigureKestrel(k=>k.Listen(IPAddress.Loopback,0));
        await using var app=builder.Build();
        app.MapMethods("/echo",["POST","GET","PATCH","DELETE"],async c=>
        {c.Response.StatusCode=422;c.Response.Headers["X-Result"]="test";await c.Response.WriteAsync(c.Request.Method+"|"+c.Request.Headers["X-Actor"]+"|"+await new StreamReader(c.Request.Body).ReadToEndAsync());});
        await app.StartAsync();var uri=new Uri(app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single()+"/echo");
        var post=await ApiClient.SendAsync(uri,"POST",new(){{"X-Actor","a"}},"<x/>",null,CancellationToken.None);
        Assert.Equal(422,post.Status);Assert.Equal("POST|a|<x/>",post.Body);Assert.Contains("X-Result",post.Headers,StringComparison.OrdinalIgnoreCase);
        var get=await ApiClient.SendAsync(uri,"GET",new(),null,null,CancellationToken.None);Assert.Equal("GET||",get.Body);
    }
    static X509Certificate2 MakeRoot()
    {
        using var key=RSA.Create(2048);var req=new CertificateRequest("CN=MeTellus ephemeral test root "+Guid.NewGuid(),key,HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1);
        req.CertificateExtensions.Add(new X509BasicConstraintsExtension(true,false,0,true));
        req.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign|X509KeyUsageFlags.CrlSign,true));
        return req.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1),DateTimeOffset.UtcNow.AddDays(1));
    }
    static X509Certificate2 MakeLeaf(X509Certificate2 root,string name,bool server)
    {
        using var key=RSA.Create(2048);var req=new CertificateRequest("CN="+name,key,HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1);
        req.CertificateExtensions.Add(new X509BasicConstraintsExtension(false,false,0,true));
        req.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature,true));
        req.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(new OidCollection{new Oid(server?"1.3.6.1.5.5.7.3.1":"1.3.6.1.5.5.7.3.2")},true));
        if(server){var san=new SubjectAlternativeNameBuilder();san.AddIpAddress(IPAddress.Loopback);req.CertificateExtensions.Add(san.Build());}
        using var publicLeaf=req.Create(root,DateTimeOffset.UtcNow.AddHours(-1),DateTimeOffset.UtcNow.AddHours(1),RandomNumberGenerator.GetBytes(16));
        using var leaf=publicLeaf.CopyWithPrivateKey(key);
        // Schannel needs a usable key container; a copied ephemeral RSA key is insufficient.
        return X509CertificateLoader.LoadPkcs12(leaf.Export(X509ContentType.Pkcs12,"test"),"test",
            OperatingSystem.IsWindows()?X509KeyStorageFlags.UserKeySet:X509KeyStorageFlags.EphemeralKeySet);
    }
    [Fact] public async Task MutualTlsUsesSelectedCertificate()
    {
        using var root=MakeRoot();using var server=MakeLeaf(root,"server",true);using var a=MakeLeaf(root,"actor-a",false);using var b=MakeLeaf(root,"actor-b",false);
        {
            var builder=WebApplication.CreateBuilder();
            builder.WebHost.ConfigureKestrel(k=>k.Listen(IPAddress.Loopback,0,listen=>listen.UseHttps(o=>
            {
                o.ServerCertificate=server;o.ClientCertificateMode=ClientCertificateMode.RequireCertificate;
                o.ClientCertificateValidation=(cert,_,_)=>cert.Thumbprint==a.Thumbprint||cert.Thumbprint==b.Thumbprint;
            })));
            await using var app=builder.Build();app.MapGet("/",(HttpContext c)=>c.Connection.ClientCertificate!.GetNameInfo(X509NameType.SimpleName,false));
            await app.StartAsync();var uri=new Uri(app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single());
            await Assert.ThrowsAnyAsync<HttpRequestException>(()=>ApiClient.SendAsync(uri,"GET",new(),null,a,CancellationToken.None));
            Assert.Equal("actor-a",(await ApiClient.SendWithTrustAsync(uri,"GET",new(),null,a,CancellationToken.None,root)).Body);
            Assert.Equal("actor-b",(await ApiClient.SendWithTrustAsync(uri,"GET",new(),null,b,CancellationToken.None,root)).Body);
            await Assert.ThrowsAnyAsync<HttpRequestException>(()=>ApiClient.SendWithTrustAsync(uri,"GET",new(),null,null,CancellationToken.None,root));
        }

    }
}
