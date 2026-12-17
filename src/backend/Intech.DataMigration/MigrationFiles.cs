using System.Text.Json;
using System.Text.RegularExpressions;
using Intech.BuildingBlocks;

namespace Intech.DataMigration;

public sealed record MigrationFile(Guid Reference,string ObjectKey,long Bytes,string Sha256,string ContentType,int QuoteReferences,string State);
public sealed record FileMigrationReport(int Entries,int Valid,int Invalid,int MissingReferences,int Orphans,List<MigrationFile> Files,string Runtime="BLOCKED actual S3; encrypted staging only");
public static class MigrationFiles
{
    public static byte[] Decode(JsonElement e)
    {
        var data=LegacyProfile.S(e,"data");if(data.Length==0||data.Length>4*1024*1024||data.Length%4!=0||!Regex.IsMatch(data,"^[A-Za-z0-9+/]*={0,2}$"))throw new MigrationFault("file_base64_invalid");
        byte[] bytes;try{bytes=Convert.FromBase64String(data);}catch{throw new MigrationFault("file_base64_invalid");}
        if(Convert.ToBase64String(bytes)!=data||bytes.Length>3*1024*1024||!e.TryGetProperty("size",out var size)||!size.TryGetInt64(out var declared)||declared!=bytes.Length)throw new MigrationFault("file_size_mismatch");
        var name=LegacyProfile.S(e,"name");if(name.Length is <1 or >200||name.Any(char.IsControl)||name.IndexOfAny(['/', '\\'])>=0)throw new MigrationFault("file_name_invalid");
        var type=LegacyProfile.S(e,"type");if(type.Length is <1 or >100||!Regex.IsMatch(type,"^[a-zA-Z0-9.+-]+/[a-zA-Z0-9.+-]+$"))throw new MigrationFault("file_type_invalid");return bytes;
    }
    public static FileMigrationReport Analyze(SortedDictionary<string,string> files,SortedDictionary<string,string> docs,string source)
    {
        var references=new Dictionary<string,int>(StringComparer.Ordinal);
        void Refs(JsonElement e)
        {
            if(e.ValueKind==JsonValueKind.Object)foreach(var p in e.EnumerateObject())
            {
                if(p.Name is "files" or "quoteFiles"&&p.Value.ValueKind==JsonValueKind.Array)foreach(var item in p.Value.EnumerateArray())
                {
                    var id=item.ValueKind==JsonValueKind.String?item.GetString()!:LegacyProfile.S(item,"id");if(id.Length>0)references[id]=references.GetValueOrDefault(id)+1;
                }
                else Refs(p.Value);
            }
            else if(e.ValueKind==JsonValueKind.Array)foreach(var child in e.EnumerateArray())Refs(child);
        }
        foreach(var raw in docs.Where(p=>p.Key.StartsWith("deals/",StringComparison.Ordinal)).Select(p=>p.Value)){using var json=JsonDocument.Parse(raw);Refs(json.RootElement);}
        var result=new List<MigrationFile>();var invalid=0;
        foreach(var (key,raw)in files)
        {
            try
            {
                using var json=JsonDocument.Parse(raw);var bytes=Decode(json.RootElement);var hash=SnapshotHash.Bytes(bytes);var id=SnapshotHash.Id(source,"files/"+key);
                result.Add(new(id,"legacy/"+id.ToString("N")+"/"+hash,bytes.Length,hash,SafeContentType(LegacyProfile.S(json.RootElement,"type")),references.GetValueOrDefault(key),"STAGED_ENCRYPTED; NOT UPLOADED"));
            }
            catch(MigrationFault){invalid++;}catch(JsonException){invalid++;}
        }
        return new(files.Count,result.Count,invalid,references.Keys.Count(k=>!files.ContainsKey(k)),files.Keys.Count(k=>!references.ContainsKey(k)),result);
    }
    private static string SafeContentType(string type)=>type is "application/pdf" or "image/png" or "image/jpeg" or "image/gif" or "image/webp" or "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet" or "application/vnd.ms-excel"?type:"application/octet-stream";
    // Provider-independent and idempotent; caller must explicitly supply an approved storage adapter.
    public static async Task UploadVerified(IObjectStorage storage,MigrationFile file,byte[] bytes,CancellationToken ct)
    {
        if(bytes.LongLength!=file.Bytes||SnapshotHash.Bytes(bytes)!=file.Sha256)throw new MigrationFault("file_checksum_mismatch");
        using var existing=new MemoryStream();
        try {await storage.CopyToAsync(file.ObjectKey,existing,ct);if(existing.Length!=file.Bytes||SnapshotHash.Bytes(existing.ToArray())!=file.Sha256)throw new MigrationFault("file_existing_object_conflict");return;}
        catch(FileNotFoundException){/* Only an explicit not-found permits a new object; never overwrite an unknown/conflicting result. */}
        await storage.PutAsync(file.ObjectKey,new MemoryStream(bytes,writable:false),file.ContentType,ct);
        using var verify=new MemoryStream();await storage.CopyToAsync(file.ObjectKey,verify,ct);
        if(verify.Length!=file.Bytes||SnapshotHash.Bytes(verify.ToArray())!=file.Sha256)throw new MigrationFault("file_uploaded_object_mismatch");
    }
}
