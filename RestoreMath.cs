using System;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;

// Build-time only. Verify the NuGet packages before extracting any files.
static class RestoreMath {
    static void Main(){
        ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
        Directory.CreateDirectory("obj/math");
        Restore("WpfMath","37622FA45D0DD18A312744EED4DA8BF55A7B297606BE87169C2BEDB443EB7BAD");
        Restore("XamlMath.Shared","E64A64E7A1827B8186C79A78CAC50CF118A02009341E109A89C02808F5D5BC8F");
    }
    static void Restore(string name,string expected){
        string id=name.ToLowerInvariant();
        string path="obj/math/"+id+".2.1.0.nupkg";
        if(!File.Exists(path)){
            using(var client=new WebClient())
                client.DownloadFile("https://api.nuget.org/v3-flatcontainer/"+id+"/2.1.0/"+id+".2.1.0.nupkg",path);
        }
        using(var hash=SHA256.Create())
            if(BitConverter.ToString(hash.ComputeHash(File.ReadAllBytes(path))).Replace("-","")!=expected)
                throw new InvalidDataException("Invalid package hash for "+path+". Clear obj/math and rebuild.");
        using(var zip=ZipFile.OpenRead(path)){
            zip.GetEntry("lib/net462/"+name+".dll").ExtractToFile("obj/math/"+name+".dll",true);
            if(name=="WpfMath")zip.GetEntry("FONT-LICENSES.md").ExtractToFile("obj/math/Fonts.md",true);
        }
    }
}
