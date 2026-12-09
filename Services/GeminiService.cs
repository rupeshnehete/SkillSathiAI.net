using System;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;

namespace SkillSathiAPI.Services
{
    public class GeminiService
    {
        private readonly HttpClient _http;
        private readonly IConfiguration _config;


        public GeminiService(HttpClient http, IConfiguration config)
        {
            _http = http;
            _config = config;
        }

        public async Task<string> GenerateTextAsync(string prompt)
        {
            var apiKey = _config["OpenRouter:ApiKey"];

            if (string.IsNullOrWhiteSpace(apiKey))
            {
                Console.WriteLine("OpenRouter API key not found.");
                return GetMockResponse(prompt);
            }

            try
            {
                var requestBody = new
                {
                    model = "google/gemini-2.5-flash",
                    messages = new[]
                    {
                    new
                    {
                        role = "user",
                        content = prompt
                    }
                },
                    temperature = 0.7,
                    max_tokens = 2000
                };

                var request = new HttpRequestMessage(
                    HttpMethod.Post,
                    "https://openrouter.ai/api/v1/chat/completions"
                );

                request.Headers.Add("Authorization", $"Bearer {apiKey}");
                request.Headers.Add("HTTP-Referer", "http://localhost:5173");
                request.Headers.Add("X-Title", "SkillSathi");

                request.Content = new StringContent(
                    JsonSerializer.Serialize(requestBody),
                    Encoding.UTF8,
                    "application/json"
                );

                var response = await _http.SendAsync(request);

                var responseContent = await response.Content.ReadAsStringAsync();

                Console.WriteLine("===== OPENROUTER STATUS =====");
                Console.WriteLine(response.StatusCode);

                Console.WriteLine("===== OPENROUTER RESPONSE =====");
                Console.WriteLine(responseContent);

                if (!response.IsSuccessStatusCode)
                {
                    return GetMockResponse(prompt);
                }

                using var document = JsonDocument.Parse(responseContent);

                var text = document.RootElement
                    .GetProperty("choices")[0]
                    .GetProperty("message")
                    .GetProperty("content")
                    .GetString();

                if (string.IsNullOrWhiteSpace(text))
                {
                    return GetMockResponse(prompt);
                }

                text = text.Trim();

                if (text.StartsWith("```json"))
                    text = text.Substring(7);

                if (text.StartsWith("```"))
                    text = text.Substring(3);

                if (text.EndsWith("```"))
                    text = text.Substring(0, text.Length - 3);

                return text.Trim();
            }
            catch (Exception ex)
            {
                Console.WriteLine("===== OPENROUTER ERROR =====");
                Console.WriteLine(ex.ToString());

                return GetMockResponse(prompt);
            }
        }

        public string BuildResumeAnalysisPrompt(
    string resumeText,
    string targetRole,
    string masterSkills)
        {
            return $@"
You are an expert ATS Resume Analyzer.

Target Job Role:
{targetRole}

Resume:
{resumeText}

Compare the resume with the required skills for a {targetRole}.

Return ONLY valid JSON.

{{
  ""atsScore"":85,
  ""summary"":""Short ATS summary"",
  ""detectedSkills"":[
      ""C#"",
      "".NET"",
      ""SQL Server""
  ],
  ""missingSkills"":[
      {{
         ""name"":""ASP.NET Core"",
         ""priority"":""High""
      }},
      {{
         ""name"":""React"",
         ""priority"":""Medium""
      }}
  ],
  ""skillMatch"":72,
  ""improvementTips"":[
      ""Learn ASP.NET Core"",
      ""Practice REST APIs"",
      ""Build React projects""
  ]
}}

Do not return markdown.

Do not return explanation.

Return JSON only.";
        }

        private string GetMockResponse(string prompt)
        {
            return @"{
        ""atsScore"":85,
        ""summary"":""Mock AI Resume Analysis"",
        ""skillMatch"":70,
        ""detectedSkills"":[
            ""C#"",
            ""SQL Server"",
            ""Git""
        ],
        ""missingSkills"":[
            {
                ""name"":""ASP.NET Core"",
                ""priority"":""High""
            },
            {
                ""name"":""React"",
                ""priority"":""Medium""
            },
            {
                ""name"":""Docker"",
                ""priority"":""Low""
            }
        ],
        ""improvementTips"":[
            ""Learn ASP.NET Core"",
            ""Practice REST APIs"",
            ""Build React projects""
        ]
    }";
        }
    }


}
