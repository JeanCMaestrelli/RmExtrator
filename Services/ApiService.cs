using System;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;

namespace RmExtrator.Services;

public class ApiService
{
    private readonly IConfiguration _config;
    private readonly HttpClient _http;

    public ApiService(IConfiguration config)
    {
        _config = config;
        _http = new HttpClient();
        var byteArray = Encoding.ASCII.GetBytes($"{_config["Api:Username"]}:{_config["Api:Password"]}");
        _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(byteArray));
    }

    public async Task<string> ConsultarAsync(string codSentenca, string codColigada, string codSistema)
    {
        var url = $"{_config["Api:BaseUrl"]}/{codSentenca}/{codColigada}/{codSistema}";
        var response = await _http.GetAsync(url);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsStringAsync();
    }
}