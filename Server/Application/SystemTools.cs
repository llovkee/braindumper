namespace Server.Application;

using OllamaSharp;
using Infrastructure;

public static class SystemTools
{
    // Globalna referencja podpinana w konstruktorze Agenta
    public static IStorageRouter Router { get; set; } = null!;

    /// <summary>
    /// Zapisz ogólny obowiązek, zadanie domowe lub życiowe do wykonania.
    /// </summary>
    /// <param name="task">Krótki opis zadania.</param>
    /// <param name="context">Kontekst i szczegóły.</param>
    [OllamaTool]
    public static string SaveActionItem(string task, string context)
    {
        Router.SaveActionItemAsync(task, context).GetAwaiter().GetResult();
        return "Zapisano zadanie.";
    }

    /// <summary>
    /// Zapisz notatkę edukacyjną, koncepcję informatyczną lub technologiczną.
    /// </summary>
    /// <param name="subject">Temat (np. Sieci, Systemy Operacyjne).</param>
    /// <param name="topic">Konkretne zagadnienie.</param>
    /// <param name="mnemonicSuggestion">Przestrzenna mnemotechnika lub pałac pamięci ułatwiający zapamiętanie.</param>
    [OllamaTool]
    public static string SaveStudyNote(string subject, string topic, string mnemonicSuggestion)
    {
        Router.SaveStudyNoteAsync(subject, topic, mnemonicSuggestion).GetAwaiter().GetResult();
        return "Zapisano notatkę.";
    }

    /// <summary>
    /// Zapisz usterkę lub zadanie serwisowe maszyny, pojazdu (np. Honda Civic), elektroniki.
    /// </summary>
    /// <param name="component">Uszkodzona część.</param>
    /// <param name="issueDescription">Opis problemu.</param>
    /// <param name="suggestedAction">Co należy zrobić (akcja naprawcza).</param>
    [OllamaTool]
    public static string SaveMaintenanceTask(string component, string issueDescription, string suggestedAction)
    {
        Router.SaveMaintenanceTaskAsync(component, issueDescription, suggestedAction).GetAwaiter().GetResult();
        return "Zapisano zadanie serwisowe.";
    }
}