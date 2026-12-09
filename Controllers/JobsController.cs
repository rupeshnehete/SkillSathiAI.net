using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.SignalR;
using SkillSathiAPI.Data;
using SkillSathiAPI.DTOs;
using SkillSathiAPI.Entities;
using SkillSathiAPI.Hubs;

namespace SkillSathiAPI.Controllers
{
    [Route("api/[controller]"), ApiController, Authorize]
    public class JobsController : ControllerBase
    {
        private readonly AppDbContext _context;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly IHubContext<NotificationHub> _notificationHubContext;

        public JobsController(AppDbContext context, UserManager<ApplicationUser> userManager, IHubContext<NotificationHub> hubContext)
        {
            _context = context;
            _userManager = userManager;
            _notificationHubContext = hubContext;
        }

        [HttpGet, AllowAnonymous]
        public async Task<IActionResult> GetJobs([FromQuery] string? search, [FromQuery] string? location, [FromQuery] string? jobType)
        {
            var query = _context.Jobs.Include(j => j.RecruiterProfile).Where(j => j.IsActive).AsQueryable();
            if (!string.IsNullOrEmpty(search)) {
                var ls = search.ToLower();
                query = query.Where(j => j.Title.ToLower().Contains(ls) || j.Description.ToLower().Contains(ls));
            }
            if (!string.IsNullOrEmpty(location)) query = query.Where(j => j.Location.ToLower() == location.ToLower());
            if (!string.IsNullOrEmpty(jobType)) query = query.Where(j => j.JobType.ToLower() == jobType.ToLower());

            return Ok(await query.OrderByDescending(j => j.CreatedAt).Select(j => new JobDTO {
                Id = j.Id, RecruiterId = j.RecruiterProfileId, CompanyName = j.RecruiterProfile.CompanyName,
                CompanyWebsite = j.RecruiterProfile.CompanyWebsite, Title = j.Title, Description = j.Description,
                Requirements = j.Requirements, Location = j.Location, SalaryRange = j.SalaryRange,
                JobType = j.JobType, IsActive = j.IsActive, CreatedAt = j.CreatedAt, ApplicationsCount = j.Applications.Count
            }).ToListAsync());
        }

        [HttpGet("{id}"), AllowAnonymous]
        public async Task<IActionResult> GetJobDetails(int id)
        {
            var job = await _context.Jobs.Include(j => j.RecruiterProfile).FirstOrDefaultAsync(j => j.Id == id);
            if (job == null) return NotFound(new { Message = "Job not found." });
            return Ok(new JobDTO {
                Id = job.Id, RecruiterId = job.RecruiterProfileId, CompanyName = job.RecruiterProfile.CompanyName,
                CompanyWebsite = job.RecruiterProfile.CompanyWebsite, Title = job.Title, Description = job.Description,
                Requirements = job.Requirements, Location = job.Location, SalaryRange = job.SalaryRange,
                JobType = job.JobType, IsActive = job.IsActive, CreatedAt = job.CreatedAt,
                ApplicationsCount = await _context.JobApplications.CountAsync(a => a.JobId == id)
            });
        }

        [HttpPost("{id}/apply")]
        public async Task<IActionResult> ApplyForJob(int id)
        {
            var uid = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrEmpty(uid) || (await _userManager.FindByIdAsync(uid))?.UserType != "Student")
                return BadRequest(new { Message = "Only students can apply." });

            if (!await _context.StudentProfiles.AnyAsync(s => s.Id == uid))
                return BadRequest(new { Message = "Please configure your student profile first." });

            var job = await _context.Jobs.FindAsync(id);
            if (job == null || !job.IsActive) return NotFound(new { Message = "Active job not found." });

            if (await _context.JobApplications.AnyAsync(a => a.JobId == id && a.StudentProfileId == uid))
                return BadRequest(new { Message = "Already applied." });

            var app = new JobApplication { JobId = id, StudentProfileId = uid, AppliedAt = DateTime.UtcNow, Status = "Applied" };
            _context.JobApplications.Add(app);
            await _context.SaveChangesAsync();
            return Ok(new { Message = "Application submitted.", ApplicationId = app.Id });
        }

        [HttpGet("applications")]
        public async Task<IActionResult> GetStudentApplications()
        {
            var uid = User.FindFirstValue(ClaimTypes.NameIdentifier);
            return Ok(await _context.JobApplications.Include(a => a.Job).ThenInclude(j => j.RecruiterProfile)
                .Where(a => a.StudentProfileId == uid).OrderByDescending(a => a.AppliedAt).Select(a => new JobApplicationDTO {
                    ApplicationId = a.Id, JobId = a.JobId, JobTitle = a.Job.Title, CompanyName = a.Job.RecruiterProfile.CompanyName,
                    Location = a.Job.Location, JobType = a.Job.JobType, AppliedAt = a.AppliedAt, Status = a.Status,
                    AiMatchScore = a.AiMatchScore, Feedback = a.Feedback, RecruiterId = a.Job.RecruiterProfileId
                }).ToListAsync());
        }

        [HttpPost]
        public async Task<IActionResult> PostJob([FromBody] CreateJobRequest request)
        {
            var uid = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrEmpty(uid) || (await _userManager.FindByIdAsync(uid))?.UserType != "Recruiter")
                return BadRequest(new { Message = "Only recruiters can post jobs." });

            if (!await _context.RecruiterProfiles.AnyAsync(r => r.Id == uid))
                return BadRequest(new { Message = "Configure your recruiter profile first." });

            var job = new Job {
                RecruiterProfileId = uid, Title = request.Title, Description = request.Description,
                Requirements = request.Requirements, Location = request.Location, SalaryRange = request.SalaryRange,
                JobType = request.JobType, IsActive = true, CreatedAt = DateTime.UtcNow
            };
            _context.Jobs.Add(job);
            await _context.SaveChangesAsync();
            return Ok(new { Message = "Job posted.", JobId = job.Id });
        }

        [HttpGet("recruiter")]
        public async Task<IActionResult> GetRecruiterJobs()
        {
            var uid = User.FindFirstValue(ClaimTypes.NameIdentifier);
            return Ok(await _context.Jobs.Include(j => j.RecruiterProfile).Where(j => j.RecruiterProfileId == uid)
                .OrderByDescending(j => j.CreatedAt).Select(j => new JobDTO {
                    Id = j.Id, RecruiterId = j.RecruiterProfileId, CompanyName = j.RecruiterProfile.CompanyName,
                    CompanyWebsite = j.RecruiterProfile.CompanyWebsite, Title = j.Title, Description = j.Description,
                    Requirements = j.Requirements, Location = j.Location, SalaryRange = j.SalaryRange,
                    JobType = j.JobType, IsActive = j.IsActive, CreatedAt = j.CreatedAt, ApplicationsCount = j.Applications.Count
                }).ToListAsync());
        }

        [HttpGet("recruiter/dashboard-stats")]
        public async Task<IActionResult> GetRecruiterDashboardStats()
        {
            var uid = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrEmpty(uid)) return Unauthorized();

            return Ok(new RecruiterDashboardStats {
                ActiveJobsCount = await _context.Jobs.CountAsync(j => j.RecruiterProfileId == uid && j.IsActive),
                TotalApplicationsCount = await _context.JobApplications.CountAsync(a => a.Job.RecruiterProfileId == uid),
                ShortlistedCount = await _context.JobApplications.CountAsync(a => a.Job.RecruiterProfileId == uid && a.Status == "Shortlisted"),
                RecentApplications = await _context.JobApplications.Include(a => a.Job).Include(a => a.StudentProfile).ThenInclude(s => s.User)
                    .Where(a => a.Job.RecruiterProfileId == uid).OrderByDescending(a => a.AppliedAt).Take(5).Select(a => new RecruiterRecentApplicationDTO {
                        ApplicationId = a.Id, StudentId = a.StudentProfileId, StudentName = a.StudentProfile.User.FullName,
                        TargetJobTitle = a.StudentProfile.TargetJobTitle, JobTitle = a.Job.Title, Status = a.Status,
                        AiMatchScore = a.AiMatchScore, AppliedAt = a.AppliedAt
                    }).ToListAsync()
            });
        }

        [HttpGet("{id}/applicants")]
        public async Task<IActionResult> GetJobApplicants(int id)
        {
            var uid = User.FindFirstValue(ClaimTypes.NameIdentifier);
            var job = await _context.Jobs.FindAsync(id);
            if (job == null) return NotFound(new { Message = "Job not found." });
            if (job.RecruiterProfileId != uid) return Forbid();

            return Ok(await _context.JobApplications.Include(a => a.StudentProfile).ThenInclude(s => s.User)
                .Include(a => a.StudentProfile).ThenInclude(s => s.Resume).Where(a => a.JobId == id).OrderByDescending(a => a.AppliedAt)
                .Select(a => new CandidateApplicationDTO {
                    ApplicationId = a.Id, StudentId = a.StudentProfileId, StudentName = a.StudentProfile.User.FullName,
                    StudentEmail = a.StudentProfile.User.Email ?? "", TargetJobTitle = a.StudentProfile.TargetJobTitle,
                    AppliedAt = a.AppliedAt, Status = a.Status, AiMatchScore = a.AiMatchScore,
                    ResumeFileName = a.StudentProfile.Resume != null ? a.StudentProfile.Resume.FileName : null
                }).ToListAsync());
        }

        [HttpPut("applications/{applicationId}/status")]
        public async Task<IActionResult> UpdateApplicationStatus(int applicationId, [FromBody] UpdateApplicationStatusRequest request)
        {
            var uid = User.FindFirstValue(ClaimTypes.NameIdentifier);
            var app = await _context.JobApplications.Include(a => a.Job).FirstOrDefaultAsync(a => a.Id == applicationId);
            if (app == null) return NotFound(new { Message = "Application not found." });
            if (app.Job.RecruiterProfileId != uid) return Forbid();

            app.Status = request.Status;
            app.Feedback = request.Feedback;
            _context.Entry(app).State = EntityState.Modified;

            var notification = new Notification {
                UserId = app.StudentProfileId, Type = "ApplicationUpdate", IsRead = false, CreatedAt = DateTime.UtcNow,
                Message = $"Your application for '{app.Job.Title}' was updated to '{request.Status}'."
            };
            _context.Notifications.Add(notification);
            await _context.SaveChangesAsync();

            try {
                await _notificationHubContext.Clients.User(app.StudentProfileId).SendAsync("ReceiveNotification", new {
                    id = notification.Id, message = notification.Message, type = notification.Type,
                    createdAt = notification.CreatedAt.ToString("o"), isRead = false
                });
            } catch {}

            return Ok(new { Message = $"Application status updated to {request.Status}." });
        }
    }
}
