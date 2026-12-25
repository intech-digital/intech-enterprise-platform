using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Intech.Notifications;

public static class NotificationRules
{
    public static readonly string[] Categories=["over","due","stale","procurement"];
    public static readonly string[] Roles=["sale","manager","director"];
    public static void Demand(bool condition,int status=403,string code="notification_forbidden",string message="Không có quyền thực hiện")
    {if(!condition)throw new NotificationFault(status,code,message);}
    public static void Match(long expected,long actual)=>Demand(expected==actual,412,"notification_conflict","Bản ghi đã đổi; tải bản mới để đối chiếu");
    public static void ValidateCategories(string[]? values)=>Demand(values is {Length:>0}&&values.Length<=Categories.Length&&values.Distinct().Count()==values.Length&&values.All(Categories.Contains),400,"notification_categories","Chọn nhóm cảnh báo hợp lệ, không trùng");
    public static void Validate(PolicyInput p)
    {
        ValidateCategories(p.Categories);Demand(p.ScanSeconds is >=30 and <=3600&&p.Roles is {Length:>0 and <=3}&&p.Roles.Distinct().Count()==p.Roles.Length&&p.Roles.All(Roles.Contains),400,"notification_policy","Chu kỳ30–3600giây; vai trò sale/manager/director không trùng");
    }
    public static string Hash(string value)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    // No confidential business content is placed on the lock screen or in the push protocol payload.
    public static string Payload(Guid inbox)=>JsonSerializer.Serialize(new{version=1,id=inbox});
    public static string Route(Guid inbox)=>"/notifications/"+inbox;
    public static byte[] Decode(string value)
    {
        if(string.IsNullOrWhiteSpace(value)||value.Any(c=>!(char.IsAsciiLetterOrDigit(c)||c is '-' or '_')))throw new NotificationFault(400,"subscription_key","Khóa đăng ký không hợp lệ");
        try{return Convert.FromBase64String(value.Replace('-','+').Replace('_','/').PadRight((value.Length+3)/4*4,'='));}catch(FormatException){throw new NotificationFault(400,"subscription_key","Khóa đăng ký không hợp lệ");}
    }
    public static void SubscriptionKeys(string p256dh,string auth)
    {
        Demand(p256dh is {Length:87}&&auth is {Length:22},400,"subscription_key","Độ dài khóa đăng ký không hợp lệ");
        var point=Decode(p256dh);Demand(point.Length==65&&point[0]==4&&Decode(auth).Length==16,400,"subscription_key","Khóa P-256/auth không hợp lệ");
        try{using var key=ECDiffieHellman.Create(new ECParameters{Curve=ECCurve.NamedCurves.nistP256,Q=new(){X=point[1..33],Y=point[33..65]}});}catch(CryptographicException){throw new NotificationFault(400,"subscription_key","Khóa P-256 không hợp lệ");}
    }
}
