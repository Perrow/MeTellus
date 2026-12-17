namespace MeTellus.Core;
public static class TestIdentifiers
{
    public static bool ValidChecksum(string digits)
    {
        if(digits.Length!=10||digits.Any(c=>c<'0'||c>'9'))return false;
        int sum=0;
        for(int i=0;i<9;i++){int v=(digits[i]-'0')*(i%2==0?2:1);sum+=v>9?v-9:v;}
        return (10-sum%10)%10==digits[9]-'0';
    }
    // A syntactically valid organization number can coincide with a real organization.
    // Use this only in isolated validation tests. Use an approved test CSV for identity lookups.
    public static string SyntheticOrganization(Random random)
    {
        var prefix="55"+random.Next(2000000,10000000).ToString("D7");
        for(char c='0';c<='9';c++)if(ValidChecksum(prefix+c))return prefix+c;
        throw new InvalidOperationException();
    }
    public static string FormatPerson(string value,string format)
    {
        var digits=value.Replace("-","").Replace("+","");
        if(digits.Length is not (10 or 12)||!ValidChecksum(digits[^10..]))throw new InvalidDataException("Ogiltigt testpersonnummer.");
        if(format.StartsWith("12")&&digits.Length!=12)throw new InvalidDataException("12-siffrigt format kräver århundrade i källan.");
        if(format.StartsWith("10"))digits=digits[^10..];
        if(format is not ("10" or "12" or "10-" or "12-"))throw new InvalidDataException("Format måste vara 10, 12, 10- eller 12-.");
        return format.EndsWith('-')?digits.Insert(digits.Length-4,"-"):digits;
    }
}
