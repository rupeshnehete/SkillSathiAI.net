using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SkillSathiAPI.Data;
using SkillSathiAPI.DTOs;
using SkillSathiAPI.Entities;

namespace SkillSathiAPI.Controllers
{
    [Route("api/[controller]"), ApiController, Authorize]
    public class ProfileController : ControllerBase
    {
        private readonly AppDbContext _context;
        private readonly UserManager<ApplicationUser> _userManager;

        public ProfileController(AppDbContext context, UserManager<ApplicationUser> userManager)
        {
            _context = context;
            _userManager = userManager;
        }

        [HttpGet("student")]
        public async Task<IActionResult> GetStudentProfile()
        {
            var uid = User.FindFirstValue(ClaimTypes.NameIdentifier);
            var user = await _userManager.FindByIdAsync(uid ?? "");
            if (user == null || user.UserType != "Student") return BadRequest("Student not found.");

            var profile = await _context.StudentProfiles.Include(s => s.StudentSkills).ThenInclude(ss => ss.Skill).Include(s => s.Resume).FirstOrDefaultAsync(s => s.Id == uid);
            if (profile == null) {
                profile = new StudentProfile { Id = uid ?? "", UserId = uid ?? "", TargetJobTitle = "Software Engineer" };
                _context.StudentProfiles.Add(profile);
                await _context.SaveChangesAsync();
            }
            return Ok(MapToStudentDTO(user, profile));
        }

        [HttpPut("student")]
        public async Task<IActionResult> UpdateStudentProfile([FromBody] UpdateStudentProfileRequest req)
        {
            var uid = User.FindFirstValue(ClaimTypes.NameIdentifier);
            var p = await _context.StudentProfiles.FirstOrDefaultAsync(s => s.Id == uid);
            if (p == null) return NotFound("Profile not found.");

            p.Bio = req.Bio; p.EducationDetails = req.EducationDetails; p.TargetJobTitle = req.TargetJobTitle;
            p.LinkedIn = req.LinkedIn; p.Github = req.Github;
            _context.Entry(p).State = EntityState.Modified;
            await _context.SaveChangesAsync();
            return Ok(new { Message = "Profile updated." });
        }

        [HttpGet("recruiter")]
        public async Task<IActionResult> GetRecruiterProfile()
        {
            var uid = User.FindFirstValue(ClaimTypes.NameIdentifier);
            var user = await _userManager.FindByIdAsync(uid ?? "");
            if (user == null || user.UserType != "Recruiter") return BadRequest("Recruiter not found.");

            var p = await _context.RecruiterProfiles.FirstOrDefaultAsync(r => r.Id == uid);
            if (p == null) {
                p = new RecruiterProfile { Id = uid ?? "", UserId = uid ?? "", CompanyName = "My Company" };
                _context.RecruiterProfiles.Add(p);
                await _context.SaveChangesAsync();
            }
            return Ok(new RecruiterProfileDTO { Id = p.Id, Email = user.Email ?? "", FullName = user.FullName, CompanyName = p.CompanyName, CompanyWebsite = p.CompanyWebsite, CompanyBio = p.CompanyBio });
        }

        [HttpPut("recruiter")]
        public async Task<IActionResult> UpdateRecruiterProfile([FromBody] UpdateRecruiterProfileRequest req)
        {
            var uid = User.FindFirstValue(ClaimTypes.NameIdentifier);
            var p = await _context.RecruiterProfiles.FirstOrDefaultAsync(r => r.Id == uid);
            if (p == null) return NotFound("Profile not found.");

            p.CompanyName = req.CompanyName; p.CompanyWebsite = req.CompanyWebsite; p.CompanyBio = req.CompanyBio;
            _context.Entry(p).State = EntityState.Modified;
            await _context.SaveChangesAsync();
            return Ok(new { Message = "Company profile updated." });
        }

        [HttpGet("student/{id}")]
        public async Task<IActionResult> GetPublicStudentProfile(string id)
        {
            var user = await _userManager.FindByIdAsync(id);
            if (user == null || user.UserType != "Student") return NotFound("Student not found.");

            var p = await _context.StudentProfiles.Include(s => s.StudentSkills).ThenInclude(ss => ss.Skill).Include(s => s.Resume).FirstOrDefaultAsync(s => s.Id == id);
            if (p == null) return NotFound("Profile not found.");
            return Ok(MapToStudentDTO(user, p));
        }

        private StudentProfileDTO MapToStudentDTO(ApplicationUser u, StudentProfile p) => new StudentProfileDTO {
            Id = p.Id, Email = u.Email ?? "", FullName = u.FullName, Bio = p.Bio, EducationDetails = p.EducationDetails,
            TargetJobTitle = p.TargetJobTitle, LinkedIn = p.LinkedIn, Github = p.Github, ResumeFileName = p.Resume?.FileName, ResumeAtsScore = p.Resume?.AtsScore,
            Skills = p.StudentSkills.Select(ss => new StudentSkillDTO { SkillId = ss.SkillId, SkillName = ss.Skill.Name, Category = ss.Skill.Category, ProficiencyLevel = ss.ProficiencyLevel }).ToList()
        };
    }
}
