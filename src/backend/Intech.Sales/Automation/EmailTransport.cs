using System.Net.Sockets;
using System.Text;
using Microsoft.Extensions.Configuration;

namespace Intech.Sales.Automation;

public sealed record EmailEnvelope(Guid DeliveryId,string To,string Subject,string Html);
public sealed record TransportResult(string Outcome,string? ErrorCode=null);
public interface IReportEmailTransport { string Mode{get;} Task<TransportResult> Send(EmailEnvelope message,CancellationToken cancellationToken); }
public sealed class DisabledReportEmailTransport : IReportEmailTransport
{
    public string Mode=>"Disabled";
    public Task<TransportResult> Send(EmailEnvelope message,CancellationToken cancellationToken)=>Task.FromResult(new TransportResult("Rejected","transport_disabled"));
}
// No external network. Only explicitly configured synthetic Demo/Test may resolve this transport.
public sealed class SyntheticEmailTransport(IConfiguration configuration) : IReportEmailTransport
{
    public string Mode=>"SyntheticFake";
    public Task<TransportResult> Send(EmailEnvelope message,CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if(!message.To.EndsWith("@example.invalid",StringComparison.Ordinal))throw new InvalidOperationException("Only synthetic recipients");
        return Task.FromResult(configuration["Reporting:FakeOutcome"] switch {"Retryable"=>new TransportResult("Retryable","synthetic_temporary_rejection"),"Rejected"=>new TransportResult("Rejected","synthetic_smtp_rejection"),"Ambiguous"=>new TransportResult("Ambiguous","synthetic_ack_lost"),_=>new TransportResult("Accepted")});
    }
}
// Dedicated loopback sink only, no AUTH/STARTTLS/real delivery provisioning in this phase.
public sealed class LocalSinkEmailTransport(IConfiguration configuration) : IReportEmailTransport
{
    public string Mode=>"LocalSmtpSink";
    public async Task<TransportResult> Send(EmailEnvelope message,CancellationToken cancellationToken)
    {
        if(!message.To.EndsWith("@example.invalid",StringComparison.Ordinal))return new("Rejected","non_synthetic_recipient");
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);timeout.CancelAfter(TimeSpan.FromSeconds(10));var ct=timeout.Token;
        using var client=new TcpClient();await client.ConnectAsync("127.0.0.1",configuration.GetValue<int>("Reporting:SinkPort"),ct);
        await using var stream=client.GetStream();using var reader=new StreamReader(stream,Encoding.ASCII,leaveOpen:true);await using var writer=new StreamWriter(stream,new UTF8Encoding(false),leaveOpen:true){AutoFlush=true,NewLine="\r\n"};
        async Task<int> Reply(){string? line;var code=0;do{line=await reader.ReadLineAsync(ct);if(line==null||line.Length<3||!int.TryParse(line[..3],out code))throw new IOException("Invalid sink response");}while(line.Length>3&&line[3]=='-');return code;}
        async Task<bool> Command(string command,int expected){await writer.WriteLineAsync(command.AsMemory(),ct);return await Reply()==expected;}
        if(await Reply()!=220||!await Command("EHLO intech.local",250)||!await Command("MAIL FROM:<reports@example.invalid>",250)||!await Command("RCPT TO:<"+message.To+">",250)||!await Command("DATA",354))return new("Rejected","sink_smtp_rejection");
        var subject=Convert.ToBase64String(Encoding.UTF8.GetBytes(message.Subject));var body=Convert.ToBase64String(Encoding.UTF8.GetBytes(message.Html),Base64FormattingOptions.InsertLineBreaks);
        var mime=$"From: reports@example.invalid\r\nTo: {message.To}\r\nMessage-ID: <{message.DeliveryId:N}@intech.local>\r\nSubject: =?utf-8?B?{subject}?=\r\nMIME-Version: 1.0\r\nContent-Type: text/html; charset=utf-8\r\nContent-Transfer-Encoding: base64\r\n\r\n{body}\r\n.";
        try{await writer.WriteLineAsync(mime.AsMemory(),ct);return await Reply()==250?new("Accepted"):new("Rejected","sink_data_rejection");}
        catch(Exception e)when(e is IOException or OperationCanceledException or SocketException){return new("Ambiguous","sink_ack_unknown");}
    }
}
