namespace Server.Application;

public record SkillDefinition(
    string Name,
    string Description,
    string Instructions,
    string RelativePath);