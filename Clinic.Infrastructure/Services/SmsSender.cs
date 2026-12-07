using System.Net.Http.Headers;
using System.Net.Http.Json;
using Clinic.Application.Common;
using Clinic.Application.Interfaces;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Clinic.Infrastructure.Services;

public class SmsSender : ISmsSender
{
    private readonly HttpClient _httpClient;
    private readonly SmsSettings _settings;
    private readonly ILogger<SmsSender> _logger;

    public SmsSender(HttpClient httpClient, IOptions<SmsSettings> settings, ILogger<SmsSender> logger)
    {
        _httpClient = httpClient;
        _settings = settings.Value;
        _logger = logger;
    }

    public async Task SendAsync(string phoneNumber, string message)
    {
        if (!_settings.Enabled || string.IsNullOrWhiteSpace(_settings.WebhookUrl))
        {
            _logger.LogInformation("SMS (stub) to {Phone} | {Message}", phoneNumber, message);
            return;
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, _settings.WebhookUrl)
        {
            Content = JsonContent.Create(new
            {
                to = phoneNumber,
                from = _settings.FromNumber,
                body = message
            })
        };

        if (!string.IsNullOrWhiteSpace(_settings.BearerToken))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _settings.BearerToken);
        }

        using var response = await _httpClient.SendAsync(request);
        response.EnsureSuccessStatusCode();
    }
}
