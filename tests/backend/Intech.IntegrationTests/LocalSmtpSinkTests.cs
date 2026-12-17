using System.Net;
using System.Net.Sockets;
using System.Text;
using Intech.Sales.Automation;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace Intech.IntegrationTests;

public sealed class LocalSmtpSinkTests
{
    [Theory][InlineData(false,false,"Accepted")][InlineData(true,false,"Ambiguous")][InlineData(false,true,"Rejected")]
    public async Task Dedicated_loopback_sink_accepts_Vietnamese_HTML_or_records_lost_ack(bool dropAck,bool reject,string expected)
    {
        using var listener=new TcpListener(IPAddress.Loopback,0);listener.Start();var port=((IPEndPoint)listener.LocalEndpoint).Port;var received="";
        var server=Task.Run(async()=>{using var socket=await listener.AcceptTcpClientAsync();await using var stream=socket.GetStream();using var reader=new StreamReader(stream,Encoding.UTF8,leaveOpen:true);await using var writer=new StreamWriter(stream,new UTF8Encoding(false),leaveOpen:true){AutoFlush=true,NewLine="\r\n"};await writer.WriteLineAsync("220 isolated-test-sink");while(true){var line=await reader.ReadLineAsync();if(line==null)break;if(reject&&line.StartsWith("RCPT TO:",StringComparison.Ordinal)){await writer.WriteLineAsync("550 synthetic recipient rejected");return;}if(line=="DATA"){await writer.WriteLineAsync("354 data");var body=new StringBuilder();while((line=await reader.ReadLineAsync())!=null&&line!=".")body.AppendLine(line);received=body.ToString();if(dropAck)return;await writer.WriteLineAsync("250 accepted");return;}await writer.WriteLineAsync("250 ok");}});
        var cfg=new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>{{"Reporting:SinkPort",port.ToString(global::System.Globalization.CultureInfo.InvariantCulture)}}).Build();var transport=new LocalSinkEmailTransport(cfg);var id=Guid.NewGuid();var result=await transport.Send(new(id,id.ToString("N")+"@example.invalid","Báo cáo kinh doanh tiếng Việt","<h1>Doanh số tháng</h1><p>1.234.567,89 ₫</p>"),CancellationToken.None);await server.WaitAsync(TimeSpan.FromSeconds(15));listener.Stop();Assert.Equal(expected,result.Outcome);if(reject){Assert.Empty(received);return;}Assert.Contains("Message-ID: <"+id.ToString("N"),received,StringComparison.Ordinal);Assert.Contains("Content-Type: text/html; charset=utf-8",received,StringComparison.Ordinal);received=received.Replace("\r\n","\n",StringComparison.Ordinal);var encoded=received[(received.IndexOf("\n\n",StringComparison.Ordinal)+2)..].Trim();Assert.Contains("Doanh số tháng",Encoding.UTF8.GetString(Convert.FromBase64String(encoded)),StringComparison.Ordinal);
    }
}
