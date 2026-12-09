using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using SkillSathiAPI.Data;
using SkillSathiAPI.DTOs;
using SkillSathiAPI.Entities;

namespace SkillSathiAPI.Controllers
{
    [Route("api/[controller]"), ApiController, Authorize(Roles = "Admin")]
    public class AdminController : ControllerBase
    {
        private readonly AppDbContext _context;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly IConfiguration _configuration;

        public AdminController(AppDbContext context, UserManager<ApplicationUser> userManager, IConfiguration configuration)
        {
            _context = context;
            _userManager = userManager;
            _configuration = configuration;
        }

        [HttpGet("stats")]
        public async Task<IActionResult> GetStats()
        {
            try {
                var apiKey = _configuration["Gemini:ApiKey"];
                return Ok(new AdminDashboardStats {
                    TotalUsers = await _userManager.Users.CountAsync(),
                    TotalStudents = await _context.StudentProfiles.CountAsync(),
                    TotalRecruiters = await _context.RecruiterProfiles.CountAsync(),
                    TotalJobs = await _context.Jobs.CountAsync(),
                    ActiveJobs = await _context.Jobs.CountAsync(j => j.IsActive),
                    TotalApplications = await _context.JobApplications.CountAsync(),
                    AppliedApplications = await _context.JobApplications.CountAsync(a => a.Status == "Applied"),
                    ShortlistedApplications = await _context.JobApplications.CountAsync(a => a.Status == "Shortlisted"),
                    RejectedApplications = await _context.JobApplications.CountAsync(a => a.Status == "Rejected"),
                    DatabaseType = _context.Database.ProviderName?.Contains("Sqlite") == true ? "SQLite" : "SQL Server",
                    GeminiStatus = (string.IsNullOrEmpty(apiKey) || apiKey == "YOUR_GEMINI_API_KEY_HERE" || apiKey.Length < 10) ? "Offline" : "Online",
                    PopularSkills = await _context.StudentSkills.Include(ss => ss.Skill).GroupBy(ss => ss.Skill.Name)
                        .Select(g => new SkillStat { SkillName = g.Key, Count = g.Count() })
                        .OrderByDescending(x => x.Count).Take(5).ToListAsync()
                });
            } catch { return StatusCode(500, new { Message = "Error loading stats." }); }
        }

        [HttpGet("users")]
        public async Task<IActionResult> GetUsers()
        {
            try {
                var users = await _userManager.Users.ToListAsync();
                var studs = await _context.StudentProfiles.Include(s => s.Resume).ToDictionaryAsync(s => s.Id);
                var recs = await _context.RecruiterProfiles.ToDictionaryAsync(r => r.Id);

                var list = users.Select(u => {
                    string info = "Administrator";
                    if (u.UserType == "Student") {
                        info = studs.TryGetValue(u.Id, out var s) 
                            ? $"Target: {s.TargetJobTitle ?? "Not Set"} (Score: {(s.Resume != null ? $"{s.Resume.AtsScore}/100" : "No Resume")})" 
                            : "Student (Incomplete)";
                    } else if (u.UserType == "Recruiter") {
                        info = recs.TryGetValue(u.Id, out var r) ? $"Company: {r.CompanyName ?? "Not Set"}" : "Recruiter (Incomplete)";
                    }
                    return new AdminUserListItem {
                        Id = u.Id, FullName = u.FullName, Email = u.Email ?? "", UserType = u.UserType,
                        CreatedAt = u.CreatedAt, IsActive = u.IsActive, ExtraInfo = info
                    };
                }).OrderByDescending(x => x.UserType == "Admin").ThenByDescending(x => x.CreatedAt).ToList();

                return Ok(list);
            } catch { return StatusCode(500, new { Message = "Error loading users." }); }
        }

        [HttpPost("users/{id}/toggle-status")]
        public async Task<IActionResult> ToggleUserStatus(string id)
        {
            if (User.FindFirstValue(ClaimTypes.NameIdentifier) == id) return BadRequest(new { Message = "Cannot toggle self." });
            var user = await _userManager.FindByIdAsync(id);
            if (user == null) return NotFound(new { Message = "User not found." });

            user.IsActive = !user.IsActive;
            var res = await _userManager.UpdateAsync(user);
            if (!res.Succeeded) return BadRequest(new { Message = "Failed to update." });
            return Ok(new { Message = "Success.", IsActive = user.IsActive });
        }

        [HttpDelete("users/{id}")]
        public async Task<IActionResult> DeleteUser(string id)
        {
            if (User.FindFirstValue(ClaimTypes.NameIdentifier) == id)
                return BadRequest(new { Message = "You cannot delete your own account." });

            var user = await _userManager.FindByIdAsync(id);

            if (user == null)
                return NotFound(new { Message = "User not found." });

            try
            {
                // Delete Notifications
                var notifications = _context.Notifications
                    .Where(x => x.UserId == id);

                _context.Notifications.RemoveRange(notifications);

                // Delete Chat Messages
                var chats = _context.ChatMessages
                    .Where(x => x.SenderId == id || x.ReceiverId == id);

                _context.ChatMessages.RemoveRange(chats);

                if (user.UserType == "Student")
                {
                    var student = await _context.StudentProfiles
                        .Include(x => x.Resume)
                        .FirstOrDefaultAsync(x => x.Id == id);

                    if (student != null)
                    {
                        // Student Skills
                        var skills = _context.StudentSkills
                            .Where(x => x.StudentProfileId == id);

                        _context.StudentSkills.RemoveRange(skills);

                        // Job Applications
                        var applications = _context.JobApplications
                            .Where(x => x.StudentProfileId == id);

                        _context.JobApplications.RemoveRange(applications);

                        // Resume
                        if (student.Resume != null)
                            _context.Resumes.Remove(student.Resume);

                        _context.StudentProfiles.Remove(student);
                    }
                }

                if (user.UserType == "Recruiter")
                {
                    var recruiter = await _context.RecruiterProfiles
                        .FirstOrDefaultAsync(x => x.Id == id);

                    if (recruiter != null)
                    {
                        var jobs = await _context.Jobs
    .Include(j => j.Applications)
    .Where(j => j.RecruiterProfileId == id)
    .ToListAsync();

                        foreach (var job in jobs)
                        {
                            _context.JobApplications.RemoveRange(job.Applications);
                        }

                        _context.Jobs.RemoveRange(jobs);

                        _context.RecruiterProfiles.Remove(recruiter);
                    }
                }

                await _context.SaveChangesAsync();

                var result = await _userManager.DeleteAsync(user);

                if (!result.Succeeded)
                {
                    return BadRequest(new
                    {
                        Message = string.Join(", ",
    result.Errors.Select(e => e.Description))
                    });
                }

                return Ok(new
                {
                    Message = "User deleted successfully."
                });
            }
            catch (Exception ex)
            {
                return BadRequest(new
                {
                    Message = ex.Message
                });
            }
        }
    }
}
