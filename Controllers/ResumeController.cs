using System;
using System.IO;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SkillSathiAPI.Data;
using SkillSathiAPI.Entities;

namespace SkillSathiAPI.Controllers
{
    [Route("api/[controller]"), ApiController, Authorize]
    public class ResumeController : ControllerBase
    {
        private readonly AppDbContext _context;
        private readonly IWebHostEnvironment _env;

        public ResumeController(AppDbContext context, IWebHostEnvironment env)
        {
            _context = context;
            _env = env;
        }

        [HttpPost("upload")]
        public async Task<IActionResult> UploadResume(IFormFile file)
        {
            var uid = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrEmpty(uid)) return Unauthorized("Invalid token.");
            if (file == null || file.Length == 0) return BadRequest("Empty file.");
            if (file.Length > 5 * 1024 * 1024) return BadRequest("Size limit 5MB.");

            var ext = Path.GetExtension(file.FileName).ToLower();
            if (ext != ".pdf" && ext != ".docx" && ext != ".doc") return BadRequest("Invalid extension.");

            if (!await _context.StudentProfiles.AnyAsync(s => s.Id == uid)) return NotFound("Profile not found.");

            try {
                var folder = Path.Combine(_env.ContentRootPath, "Uploads", "Resumes");
                if (!Directory.Exists(folder)) Directory.CreateDirectory(folder);

                var old = await _context.Resumes.FirstOrDefaultAsync(r => r.StudentProfileId == uid);
                if (old != null) {
                    if (System.IO.File.Exists(old.FilePath)) System.IO.File.Delete(old.FilePath);
                    _context.Resumes.Remove(old);
                    await _context.SaveChangesAsync();
                }

                var path = Path.Combine(folder, $"resume_{uid}_{DateTime.UtcNow.Ticks}{ext}");
                using (var s = new FileStream(path, FileMode.Create)) await file.CopyToAsync(s);

                var resume = new Resume { StudentProfileId = uid ?? "", FileName = file.FileName, FilePath = path, UploadedAt = DateTime.UtcNow };
                _context.Resumes.Add(resume);
                await _context.SaveChangesAsync();
                return Ok(new { Message = "Success.", FileName = file.FileName });
            } catch { return StatusCode(500, "Upload failed."); }
        }

        [HttpGet("download")]
        public async Task<IActionResult> DownloadResume() => await DeliverResume(User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "");

        [HttpDelete]
        public async Task<IActionResult> DeleteResume()
        {
            var uid = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrEmpty(uid)) return Unauthorized("Invalid token.");
            var resume = await _context.Resumes.FirstOrDefaultAsync(r => r.StudentProfileId == uid);
            if (resume == null) return NotFound("No resume.");

            try {
                if (System.IO.File.Exists(resume.FilePath)) System.IO.File.Delete(resume.FilePath);
                _context.Resumes.Remove(resume);
                await _context.SaveChangesAsync();
                return Ok("Deleted.");
            } catch { return StatusCode(500, "Delete failed."); }
        }

        [HttpGet("download/{studentId}")]
        public async Task<IActionResult> DownloadStudentResume(string studentId)
        {
            if (User.FindFirstValue(ClaimTypes.Role) != "Recruiter") return BadRequest("Recruiter only.");
            if (string.IsNullOrEmpty(studentId)) return BadRequest("Student ID missing.");
            return await DeliverResume(studentId);
        }

        private async Task<IActionResult> DeliverResume(string studentId)
        {
            if (string.IsNullOrEmpty(studentId)) return NotFound("Not found.");
            var resume = await _context.Resumes.FirstOrDefaultAsync(r => r.StudentProfileId == studentId);
            if (resume == null || !System.IO.File.Exists(resume.FilePath)) return NotFound("Not found.");

            var bytes = await System.IO.File.ReadAllBytesAsync(resume.FilePath);
            var mime = resume.FileName.EndsWith(".docx") ? "application/vnd.openxmlformats-officedocument.wordprocessingml.document" 
                     : resume.FileName.EndsWith(".doc") ? "application/msword" : "application/pdf";
            return File(bytes, mime, resume.FileName);
        }
    }
}
