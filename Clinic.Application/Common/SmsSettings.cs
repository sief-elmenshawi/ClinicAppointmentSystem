namespace Clinic.Application.Common;

public class SmsSettings
{
    public bool Enabled { get; set; }
    public string WebhookUrl { get; set; } = string.Empty;
    public string? BearerToken { get; set; }
    public string? FromNumber { get; set; }
}
