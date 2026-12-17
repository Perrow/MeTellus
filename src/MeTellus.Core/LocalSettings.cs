using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
namespace MeTellus.Core;
public sealed class LocalSettings
{
    public string Root {get;set;}="";
    public string Certificates {get;set;}="";
    public string Theme {get;set;}="System";
    public Dictionary<string,string> ProtectedPasswords {get;set;}=[];
    public static string PathName=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"MeTellus","settings.json");
    public static LocalSettings Load()=>File.Exists(PathName)?JsonSerializer.Deserialize<LocalSettings>(File.ReadAllText(PathName),Workspace.Json)??new():new();
    public void Save(){Directory.CreateDirectory(Path.GetDirectoryName(PathName)!);File.WriteAllText(PathName,JsonSerializer.Serialize(this,Workspace.Json));}
    public void Remember(string certificatePath,string password)
    {
        if(!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("Sparade lösenord stöds för närvarande endast på Windows.");
        ProtectedPasswords[certificatePath]=Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(password),null,DataProtectionScope.CurrentUser));Save();
    }
    public string? Password(string certificatePath)
    {
        if(!OperatingSystem.IsWindows()||!ProtectedPasswords.TryGetValue(certificatePath,out var value)) return null;
        return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(value),null,DataProtectionScope.CurrentUser));
    }
    public void Forget(string certificatePath){ProtectedPasswords.Remove(certificatePath);Save();}
}
