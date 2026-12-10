using System.Net.Http.Headers;
using System.Net.Http.Json;

namespace LaboratHora.Web.Services;

public class ResendEmailService : IEmailService
{
    private const string Endpoint = "https://api.resend.com/emails";

    private readonly HttpClient _httpClient;
    private readonly IConfiguration _configuration;
    private readonly ILogger<ResendEmailService> _logger;

    public ResendEmailService(
        HttpClient httpClient,
        IConfiguration configuration,
        ILogger<ResendEmailService> logger)
    {
        _httpClient = httpClient;
        _configuration = configuration;
        _logger = logger;
    }

    public async Task EnviarAsync(string para, string assunto, string html)
    {
        var apiKey = _configuration["Resend:ApiKey"];
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            _logger.LogWarning(
                "Resend:ApiKey não está configurada; o e-mail para {Destinatario} não foi enviado.",
                para);
            throw new InvalidOperationException(
                "Resend:ApiKey não está configurada. O e-mail não pode ser enviado.");
        }

        var from = _configuration["Resend:From"] ?? "LaboratHora <onboarding@resend.dev>";

        using var request = new HttpRequestMessage(HttpMethod.Post, Endpoint);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        request.Content = JsonContent.Create(new
        {
            from,
            to = new[] { para },
            subject = assunto,
            html
        });

        using var response = await _httpClient.SendAsync(request);
        if (!response.IsSuccessStatusCode)
        {
            var corpo = await response.Content.ReadAsStringAsync();
            throw new HttpRequestException(
                $"Falha ao enviar e-mail pelo Resend (HTTP {(int)response.StatusCode}): {corpo}");
        }
    }
}
