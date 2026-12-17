using System.Text.Json;
using Intech.BuildingBlocks;
using Intech.DataMigration;
using Xunit;

namespace Intech.UnitTests;

public sealed class MigrationFileTests
{
    private static JsonElement File(string data="JVBERi1zeW50aGV0aWM=",int size=14,string name="synthetic.pdf")=>JsonSerializer.SerializeToElement(new{data,size,name,type="application/pdf"});
    [Fact]
    public void File_decoding_preserves_exact_bytes_and_rejects_size_base64_and_path_mismatches()
    {
        var data=Convert.ToBase64String("synthetic-only"u8);var e=File(data,14);Assert.Equal("synthetic-only"u8.ToArray(),MigrationFiles.Decode(e));
        Assert.Throws<MigrationFault>(()=>MigrationFiles.Decode(File("%%invalid",1)));Assert.Throws<MigrationFault>(()=>MigrationFiles.Decode(File(data,1)));Assert.Throws<MigrationFault>(()=>MigrationFiles.Decode(File(data,14,"../bad.pdf")));
    }
    [Fact]
    public async Task Verified_upload_is_idempotent_and_rejects_existing_or_source_checksum_conflicts()
    {
        var bytes="synthetic-file-bytes"u8.ToArray();var file=new MigrationFile(Guid.NewGuid(),"legacy/synthetic/"+SnapshotHash.Bytes(bytes),bytes.Length,SnapshotHash.Bytes(bytes),"application/pdf",1,"TEST");var storage=new MemoryStorage();
        await MigrationFiles.UploadVerified(storage,file,bytes,CancellationToken.None);await MigrationFiles.UploadVerified(storage,file,bytes,CancellationToken.None);Assert.Equal(1,storage.Writes);
        await Assert.ThrowsAsync<MigrationFault>(()=>MigrationFiles.UploadVerified(storage,file,"different"u8.ToArray(),CancellationToken.None));storage.Content="corrupted"u8.ToArray();await Assert.ThrowsAsync<MigrationFault>(()=>MigrationFiles.UploadVerified(storage,file,bytes,CancellationToken.None));Assert.Equal(1,storage.Writes);
    }
    [Fact]
    public void Provider_envelope_does_not_imply_independently_verified_consistency_or_completeness()
    {
        var vault=new ProtectedWorkspace(Path.Combine(Path.GetTempPath(),"intech-provider-test-"+Guid.NewGuid().ToString("N")));
        var bytes=JsonSerializer.SerializeToUtf8Bytes(new{schemaVersion=1,@namespace="qlkd:",sourceIdentity=new string('a',64),providerReceipt="synthetic",ownerApprovesExport=true,collections=new{docs=new Dictionary<string,string>{{"customers/synthetic","{}"}}}});
        var snapshot=ProviderSnapshot.Ingest(vault,bytes);Assert.False(snapshot.TransactionalSnapshot);Assert.False(snapshot.Inventory.CompleteNamespace);Assert.Contains("pw",snapshot.MissingCollections);SourceDiscovery.Verify(vault,snapshot);
        Assert.NotEqual(SnapshotHash.Id("database-a","customers/same-id"),SnapshotHash.Id("database-b","customers/same-id"));
    }
    private sealed class MemoryStorage:IObjectStorage
    {
        public byte[]? Content{get;set;}public int Writes{get;private set;}
        public async Task PutAsync(string key,Stream content,string contentType,CancellationToken ct){Writes++;using var output=new MemoryStream();await content.CopyToAsync(output,ct);Content=output.ToArray();}
        public Task CopyToAsync(string key,Stream destination,CancellationToken ct)=>Content==null?throw new FileNotFoundException():destination.WriteAsync(Content,ct).AsTask();
        public Task DeleteAsync(string key,CancellationToken ct)=>throw new InvalidOperationException("Never needed for immutable migration writes");
    }
}
