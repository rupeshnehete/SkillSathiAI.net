namespace SkillSathiAPI.Entities
{
    public class JobRoleSkill
    {
        public int Id { get; set; }

        public string RoleName { get; set; } = string.Empty;

        public int SkillId { get; set; }

        public Skill Skill { get; set; } = null!;

        public string Priority { get; set; } = "Medium";
    }
}