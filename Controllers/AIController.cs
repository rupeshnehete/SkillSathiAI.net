using System;
using System.IO;
using System.Linq;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SkillSathiAPI.Data;
using SkillSathiAPI.Entities;
using SkillSathiAPI.Services;
using UglyToad.PdfPig;

namespace SkillSathiAPI.Controllers
{
    [Route("api/[controller]"), ApiController, Authorize]
    public class AIController : ControllerBase
    {
        private readonly AppDbContext _context;
        private readonly GeminiService _geminiService;

        public AIController(AppDbContext context, GeminiService geminiService)
        {
            _context = context;
            _geminiService = geminiService;
        }

        [HttpPost("analyze-resume")]
        public async Task<IActionResult> AnalyzeResume()
        {
            var uid = User.FindFirstValue(ClaimTypes.NameIdentifier);
            var resume = await _context.Resumes.FirstOrDefaultAsync(r => r.StudentProfileId == uid);
            if (resume == null) return BadRequest(new { Message = "No resume uploaded." });

            var profile = await _context.StudentProfiles
    .Include(s => s.User)
    .FirstOrDefaultAsync(s => s.Id == uid);
            var targetJob = profile?.TargetJobTitle ?? "Software Engineer";

            try {
                string text = System.IO.File.Exists(resume.FilePath) && Path.GetExtension(resume.FileName).ToLower() == ".pdf" 
                    ? ExtractTextFromPdf(resume.FilePath) 
                    : $"Name: {profile?.User?.FullName}. Target: {targetJob}. Bio: {profile?.Bio}. Ed: {profile?.EducationDetails}";

                text = text.Length > 8000 ? text.Substring(0, 8000) : text;
                var skills = string.Join(", ", await _context.Skills.Select(s => s.Name).ToListAsync());

                var prompt = _geminiService.BuildResumeAnalysisPrompt(
    text,
    targetJob,
    skills
); ;

                var aiResponse = await _geminiService.GenerateTextAsync(prompt);

                int atsScore = 70;

                try
                {
                    using var doc = JsonDocument.Parse(aiResponse);

                    var root = doc.RootElement;

                    if (root.TryGetProperty("atsScore", out var score))
                        atsScore = score.GetInt32();

                    Console.WriteLine(root.GetProperty("summary").GetString());

                    Console.WriteLine(root.GetProperty("skillMatch").GetInt32());

                    Console.WriteLine(root.GetProperty("detectedSkills"));

                    Console.WriteLine(root.GetProperty("missingSkills"));

                    Console.WriteLine(root.GetProperty("improvementTips"));
                }
                catch (Exception ex)
                {
                    Console.WriteLine(ex.Message);
                }

                resume.AtsScore = atsScore;
                resume.RawTextContent = text;
                resume.FeedbackJson = aiResponse;
                _context.Entry(resume).State = EntityState.Modified;
                await _context.SaveChangesAsync();

                return Ok(new { Message = "Success.", AtsScore = atsScore, Analysis = aiResponse });
            } catch {
                return StatusCode(500, new { Message = "Error during AI analysis." });
            }
        }

        [HttpGet("resume-analysis")]
        public async Task<IActionResult> GetResumeAnalysis()
        {
            var uid = User.FindFirstValue(ClaimTypes.NameIdentifier);
            var resume = await _context.Resumes.FirstOrDefaultAsync(r => r.StudentProfileId == uid);
            if (resume == null || resume.AtsScore == null) return NotFound(new { Message = "No analysis found." });
            return Ok(new { AtsScore = resume.AtsScore, AnalysisJson = resume.FeedbackJson });
        }

        [HttpGet("mock-interview")]
        public async Task<IActionResult> GetMockInterviewQuestions()
        {
            var uid = User.FindFirstValue(ClaimTypes.NameIdentifier);
            var profile = await _context.StudentProfiles.Include(s => s.Resume).FirstOrDefaultAsync(s => s.Id == uid);
            if (profile == null) return NotFound(new { Message = "Profile not found." });

            var job = profile.TargetJobTitle;
            var text = profile.Resume?.RawTextContent ?? "Empty resume.";

            try {
                var prompt = $@"Expert mock interviewer for '{job}'. Based on resume: ""{text}"", generate exactly 5 multiple choice questions (MCQs), each having exactly 4 options and one correctAnswer. Do NOT generate open-ended or theory questions. Return valid JSON array ONLY: [{{""id"": 1, ""question"": ""q"", ""options"": [""o1"", ""o2"", ""o3"", ""o4""], ""correctAnswer"": ""o1"", ""category"": ""Technical""}}]";
                var res = await _geminiService.GenerateTextAsync(prompt);

                // Try cleaning markdown block markers if present
                var cleanedRes = res.Trim();
                if (cleanedRes.StartsWith("```")) {
                    var lines = cleanedRes.Split('\n');
                    var nonMarkerLines = lines.Where(l => !l.Trim().StartsWith("```")).ToArray();
                    cleanedRes = string.Join("\n", nonMarkerLines).Trim();
                }

                bool ok = false;
                try {
                    using var doc = JsonDocument.Parse(cleanedRes);
                    if (doc.RootElement.ValueKind == JsonValueKind.Array && doc.RootElement.GetArrayLength() > 0) {
                        ok = doc.RootElement.EnumerateArray().All(q => 
                            q.TryGetProperty("options", out var opts) && 
                            opts.ValueKind == JsonValueKind.Array && 
                            opts.GetArrayLength() == 4 &&
                            q.TryGetProperty("correctAnswer", out _) &&
                            q.TryGetProperty("question", out _)
                        );
                        if (ok) {
                            res = cleanedRes;
                        }
                    }
                } catch {}

                if (!ok) {
                    res = @"[
                        { 
                            ""id"": 1, 
                            ""question"": ""Which lifecycle method is called after a component is rendered in React?"", 
                            ""options"": [""componentWillMount"", ""componentDidMount"", ""componentWillUnmount"", ""componentDidUpdate""], 
                            ""correctAnswer"": ""componentDidMount"", 
                            ""category"": ""Technical"" 
                        },
                        { 
                            ""id"": 2, 
                            ""question"": ""What does the 'S' in SOLID design principles stand for?"", 
                            ""options"": [""Single Responsibility"", ""State Management"", ""System Integration"", ""Structural Pattern""], 
                            ""correctAnswer"": ""Single Responsibility"", 
                            ""category"": ""Technical"" 
                        },
                        { 
                            ""id"": 3, 
                            ""question"": ""Which index type physically reorders the records in a SQL database table?"", 
                            ""options"": [""Non-clustered Index"", ""Secondary Index"", ""Clustered Index"", ""Filtered Index""], 
                            ""correctAnswer"": ""Clustered Index"", 
                            ""category"": ""Technical"" 
                        },
                        { 
                            ""id"": 4, 
                            ""question"": ""What is the best way to handle a technical disagreement in a software team?"", 
                            ""options"": [
                                ""Insist on your solution without discussion"", 
                                ""Discuss the pros and cons objectively using data and reach a team consensus"", 
                                ""Ignore the disagreement and write duplicate code"", 
                                ""Escalate directly to executive management without talking to the team""
                            ], 
                            ""correctAnswer"": ""Discuss the pros and cons objectively using data and reach a team consensus"", 
                            ""category"": ""Behavioral"" 
                        },
                        { 
                            ""id"": 5, 
                            ""question"": ""If a project is running behind schedule, what is the most responsible action?"", 
                            ""options"": [
                                ""Work extra hours in secret without telling anyone"", 
                                ""Communicate the delay early with stakeholders and discuss scoping down or adjustments"", 
                                ""Blame other team members for the delays"", 
                                ""Submit fake status reports claiming everything is on time""
                            ], 
                            ""correctAnswer"": ""Communicate the delay early with stakeholders and discuss scoping down or adjustments"", 
                            ""category"": ""Behavioral"" 
                        }
                    ]";
                }
                return Content(res, "application/json");
            } catch {
                return StatusCode(500, new { Message = "Error generating interview." });
            }
        }

        private string ExtractTextFromPdf(string path)
        {
            try {
                var sb = new StringBuilder();
                using (var pdf = PdfDocument.Open(path)) {
                    foreach (var page in pdf.GetPages()) sb.Append(page.Text).Append(" ");
                }
                return sb.ToString().Trim();
            } catch { return string.Empty; }
        }
    }
}
