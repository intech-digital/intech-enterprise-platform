namespace Intech.Notifications;

public static class PushEndpointPolicy
{
    // Registration allowlist is not an egress authorization. Runtime external sends remain disabled.
    public static Uri Validate(string endpoint,bool allowSynthetic=false)
    {
        NotificationRules.Demand(!string.IsNullOrEmpty(endpoint)&&endpoint.Length<=2048&&Uri.TryCreate(endpoint,UriKind.Absolute,out _),400,"push_endpoint","Địa chỉ dịch vụ push không hợp lệ");
        var uri=new Uri(endpoint);
        var host=uri.IdnHost.ToLowerInvariant();
        var approved=(host=="fcm.googleapis.com"&&(uri.AbsolutePath.StartsWith("/fcm/send/",StringComparison.Ordinal)||uri.AbsolutePath.StartsWith("/wp/",StringComparison.Ordinal)))
            ||host=="updates.push.services.mozilla.com"&&uri.AbsolutePath.StartsWith("/wpush/v2/",StringComparison.Ordinal)
            ||host=="web.push.apple.com"&&uri.AbsolutePath.Length>10
            ||allowSynthetic&&host=="push.example.invalid"&&uri.AbsolutePath.StartsWith("/subscriptions/",StringComparison.Ordinal);
        NotificationRules.Demand(approved&&uri.Scheme=="https"&&uri.Port==443&&uri.UserInfo.Length==0&&uri.Query.Length==0&&uri.Fragment.Length==0&&uri.AbsolutePath.Length>=15&&!uri.AbsolutePath.Contains('%')&&!endpoint.Any(char.IsControl),400,"push_endpoint","Dịch vụ push chưa được duyệt hoặc địa chỉ không an toàn");
        return uri;
    }
}
