using System.Text.RegularExpressions;
using Intech.BuildingBlocks;
using Intech.BuildingBlocks.Core;
using Intech.Sales.Application;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Intech.Sales.Automation;

public static class ReportingRuntime
{
    public static bool Synthetic(IConfiguration config,string environment)
    {
        if(environment=="Packaging")return PackagingSafety.IsSynthetic(config,environment);
        if(environment=="Staging")return DeploymentSafety.IsSynthetic(config,environment);
        if(environment is not("Test" or "Demo"))return false;
        try{var c=new NpgsqlConnectionStringBuilder(config.GetConnectionString("Postgres"));return LocalSafety.IsLoopback(c.Host)&&Regex.IsMatch(c.Database??"","^intech_(test|demo)_[a-f0-9]{32}$");}catch{return false;}
    }
    public static void Validate(IConfiguration config,string environment)
    {
        var mode=config["Reporting:Transport"]??"Disabled";if(mode is not("Disabled" or "SyntheticFake" or "LocalSmtpSink"))throw new InvalidOperationException("Unsupported report transport");
        if(mode=="SyntheticFake"&&config["Reporting:FakeOutcome"] is not(null or "Accepted" or "Retryable" or "Rejected" or "Ambiguous"))throw new InvalidOperationException("Unsupported synthetic outcome");
        if((mode!="Disabled"||config.GetValue<bool>("Reporting:WorkerEnabled"))&&!Synthetic(config,environment))throw new InvalidOperationException("Reporting execution requires isolated synthetic Test/Demo");
        if(mode=="LocalSmtpSink"&&(config["Reporting:SinkHost"]!="127.0.0.1"||config.GetValue<int>("Reporting:SinkPort") is <1024 or >65535||!config.GetValue<bool>("Reporting:SinkOwned")))throw new InvalidOperationException("Verified dedicated Local sink required");
    }
    public static IServiceCollection AddSalesAutomation(this IServiceCollection services,string environment)
    {
        services.AddScoped<AlertEngine>();services.AddScoped<ReportAccess>();services.AddScoped<ReportEngine>();services.AddScoped<ReportCoordinator>();
        services.AddSingleton<IReportEmailTransport>(sp=>{var c=sp.GetRequiredService<IConfiguration>();Validate(c,environment);return c["Reporting:Transport"] switch{"SyntheticFake"=>new SyntheticEmailTransport(c),"LocalSmtpSink"=>new LocalSinkEmailTransport(c),_=>new DisabledReportEmailTransport()};});return services;
    }
}
