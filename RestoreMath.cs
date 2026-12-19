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
        Fetch("qjs.exe","https://github.com/quickjs-ng/quickjs/releases/download/v0.18.0/qjs-windows-x86_64.exe",
            "FF03398D74EA6E6BD3A8E58058F7003225ABCAC229D7D57775B7AAAE812A49C7");
        Fetch("resvg.zip","https://github.com/linebender/resvg/releases/download/v0.51.0/resvg-win-x86_64.zip",
            "A8CF69EE6452141D1014DB2474DE27BDCBCC7C2C3F0985C30006282BCE580762");
        Fetch("qjs-license","https://raw.githubusercontent.com/quickjs-ng/quickjs/v0.18.0/LICENSE",
            "96F73F9D2A16C21A36B418F06073BE26E7D6D5E7C1BC99756B21A4F2C74EF171");
        Fetch("resvg-license","https://raw.githubusercontent.com/linebender/resvg/v0.51.0/LICENSE-MIT",
            "F5D934DC281B44E0003EE461AC740B18B6629A454DECD872C774D34E4EE0B21D");
        using(var source=ZipFile.OpenRead("obj/resvg.zip"))
            source.GetEntry("resvg.exe").ExtractToFile("obj/resvg.exe",true);
        using(var file=File.Create("obj/engine.zip"))
        using(var zip=new ZipArchive(file,ZipArchiveMode.Create)){
            foreach(var path in new[]{"qjs.exe","resvg.exe","qjs-license","resvg-license","math/engine.js","math/NOTICE.txt"})
                zip.CreateEntryFromFile("obj/"+path,Path.GetFileName(path));
        }
    }
    static void Fetch(string name,string url,string expected){
        string path="obj/"+name;
        if(!File.Exists(path))using(var client=new WebClient()){
            client.Headers["User-Agent"]="Glance-build";
            client.DownloadFile(url,path);
        }
        using(var hash=SHA256.Create())
            if(BitConverter.ToString(hash.ComputeHash(File.ReadAllBytes(path))).Replace("-","")!=expected)
                throw new InvalidDataException("Invalid package hash for "+path);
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
