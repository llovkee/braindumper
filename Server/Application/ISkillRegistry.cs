namespace Server.Application;

public interface ISkillRegistry
{
    IReadOnlyList<SkillDefinition> GetAllSkills();
    SkillDefinition GetSkillOrDefault(string name);
    string GetCorePrompt();
    void Reload();
}