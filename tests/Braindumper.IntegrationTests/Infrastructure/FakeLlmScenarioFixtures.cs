using System.Text.Json;
using Braindumper.Application.Pipeline;

namespace Braindumper.IntegrationTests.Infrastructure;

internal static class FakeLlmScenarioFixtures
{
    public static DecomposeLlmResponse BuildDecomposeResponse(string userPrompt)
    {
        if (userPrompt.Contains("MULTITHREAD:", StringComparison.OrdinalIgnoreCase))
        {
            return BuildMultiThreadDecompose();
        }

        if (userPrompt.Contains("OVERWHELM_MIX:", StringComparison.OrdinalIgnoreCase))
        {
            return BuildOverwhelmMixDecompose();
        }

        if (userPrompt.Contains("CALENDAR_ACTION:", StringComparison.OrdinalIgnoreCase))
        {
            return BuildCalendarEventDecompose();
        }

        if (userPrompt.Contains("META_RULE_V1:", StringComparison.OrdinalIgnoreCase))
        {
            return BuildMetaRuleDecompose(
                title: "Regula folderu spotkan",
                content: "Zapisuj notatki ze spotkan w folderze spotkania/.",
                trigger: "Gdy zrzut dotyczy spotkania",
                instructions: "Zapisuj notatki ze spotkan w folderze spotkania/.");
        }

        if (userPrompt.Contains("META_RULE_V2:", StringComparison.OrdinalIgnoreCase))
        {
            return BuildMetaRuleDecompose(
                title: "Aktualizacja reguly folderu spotkan",
                content: "Zapisuj notatki ze spotkan w folderze spotkania/ i dodawaj 3 punkty akcji.",
                trigger: "Gdy zrzut dotyczy spotkania lub rozmowy",
                instructions: "Zapisuj w spotkania/ i dodawaj 3 punkty akcji.");
        }

        if (userPrompt.Contains("CRASH_RECOVERY:", StringComparison.OrdinalIgnoreCase))
        {
            return new DecomposeLlmResponse(
            [
                new DecomposedAtomDto(
                    Kind: "Task",
                    Title: "Odtworzony zrzut po restarcie",
                    Content: "Zrzut odzyskany automatycznie z kolejki SQLite WAL po starcie hosta.",
                    Tags: ["recovery", "wal"],
                    ActivationFriction: "Low",
                    RequiredEnergy: "Low",
                    MicroStep: "Zweryfikuj plik w Vault.")
            ]);
        }

        return new DecomposeLlmResponse(
        [
            new DecomposedAtomDto(
                Kind: "Task",
                Title: "Zadanie ze zrzutu",
                Content: "Domyslny atom utworzony z zrzutu mysli.",
                Tags: ["ogolne"],
                ActivationFriction: "Low",
                RequiredEnergy: "Low",
                MicroStep: "Wykonaj pierwszy maly krok.")
        ]);
    }

    public static EnrichAtomLlmResponse BuildEnrichResponse(string userPrompt)
    {
        if (userPrompt.Contains("Aktualizacja reguly folderu spotkan", StringComparison.OrdinalIgnoreCase))
        {
            return new EnrichAtomLlmResponse(
                RuleName: "Folder spotkan",
                RuleTrigger: "Gdy zrzut dotyczy spotkania lub rozmowy",
                RuleInstructions: "Zapisuj w spotkania/ i dodawaj 3 punkty akcji.",
                RuleChangeSummary: "Dodanie 3 punktow akcji do notatek ze spotkan");
        }

        if (userPrompt.Contains("Regula folderu spotkan", StringComparison.OrdinalIgnoreCase))
        {
            return new EnrichAtomLlmResponse(
                RuleName: "Folder spotkan",
                RuleTrigger: "Gdy zrzut dotyczy spotkania",
                RuleInstructions: "Zapisuj notatki ze spotkan w folderze spotkania/.",
                RuleChangeSummary: "Utworzenie reguly folderu spotkan");
        }

        if (userPrompt.Contains("Zmeczenie po spotkaniach", StringComparison.OrdinalIgnoreCase))
        {
            return new EnrichAtomLlmResponse(
                Observations: "Dlugi blok spotkan obnizyl dostepna uwage.",
                Emotions: "Zmeczenie i lekkie napiecie poznawcze.");
        }

        return new EnrichAtomLlmResponse();
    }

    public static ActionPlanLlmResponse BuildActionPlanResponse(string userPrompt)
    {
        if (!userPrompt.Contains("Przeglad architektury", StringComparison.OrdinalIgnoreCase))
        {
            return new ActionPlanLlmResponse([]);
        }

        JsonElement payload = JsonSerializer.SerializeToElement(new
        {
            title = "Przeglad architektury",
            startUtc = "2026-12-09T10:00:00Z",
            durationMinutes = 45,
            description = "Przeglad modulu API i integracji"
        });

        return new ActionPlanLlmResponse(
        [
            new PlannedActionDto(
                ActionType: "CreateCalendarEvent",
                AtomIndex: 0,
                HumanSummary: "Dodaj spotkanie 'Przeglad architektury' do kalendarza (.ics)",
                Reason: "Wykryto konkretny termin spotkania w zrzucie.",
                Payload: payload)
        ]);
    }

    private static DecomposeLlmResponse BuildMultiThreadDecompose() =>
        new(
        [
            new DecomposedAtomDto(
                Kind: "Task",
                Title: "Przygotowac raport kwartalny",
                Content: "Zebrac metryki wydajnosci i wyslac szkic raportu kwartalnego do zespolu.",
                Tags: ["raport", "praca"],
                EmotionalValence: -0.2,
                Arousal: 0.5,
                ActivationFriction: "Medium",
                RequiredEnergy: "Medium",
                Urgency: "Soon",
                MicroStep: "Otworz arkusz metryk i wpisz 3 naglowki sekcji."),
            new DecomposedAtomDto(
                Kind: "Knowledge",
                Title: "Indeks FTS5 w SQLite",
                Content: "SQLite FTS5 z tokenizerem unicode61 remove_diacritics 2 ulatwia wyszukiwanie polskich znakow.",
                Tags: ["sqlite", "fts5"],
                EmotionalValence: 0.4,
                Arousal: 0.3,
                ActivationFriction: "Low",
                RequiredEnergy: "Low",
                MnemonicCue: "unicode61 + remove_diacritics 2 = polskie znaki bez ogonkow"),
            new DecomposedAtomDto(
                Kind: "Reflection",
                Title: "Zmeczenie po spotkaniach",
                Content: "Po dlugim bloku spotkan czuje spadek koncentracji i lekkie napiecie.",
                Tags: ["energia", "refleksja"],
                EmotionalValence: -0.5,
                Arousal: 0.65,
                ActivationFriction: "Low",
                RequiredEnergy: "Low")
        ]);

    private static DecomposeLlmResponse BuildOverwhelmMixDecompose() =>
        new(
        [
            new DecomposedAtomDto(
                Kind: "Task",
                Title: "Ciezka migracja architektury",
                Content: "Przepisac caly modul rozliczen bez jasnego kroku startowego.",
                Tags: ["architektura"],
                EmotionalValence: -0.6,
                Arousal: 0.8,
                ActivationFriction: "Medium",
                RequiredEnergy: "High",
                Urgency: "Soon",
                MicroStep: null),
            new DecomposedAtomDto(
                Kind: "Task",
                Title: "Wyslac krotkie potwierdzenie terminu",
                Content: "Potwierdzic termin spotkania jednym zdaniem.",
                Tags: ["komunikacja"],
                EmotionalValence: 0.1,
                Arousal: 0.2,
                ActivationFriction: "Low",
                RequiredEnergy: "Low",
                Urgency: "Soon",
                MicroStep: "Napisz jedno zdanie potwierdzajace termin."),
            new DecomposedAtomDto(
                Kind: "Task",
                Title: "Zapisac pierwszy punkt notatki",
                Content: "Rozpoczac notatke ze sprintu od pojedynczego punktu.",
                Tags: ["sprint"],
                EmotionalValence: -0.2,
                Arousal: 0.4,
                ActivationFriction: "High",
                RequiredEnergy: "Medium",
                Urgency: "None",
                MicroStep: "Otworz plik sprint.md i dopisz 1 punkt."),
            new DecomposedAtomDto(
                Kind: "Task",
                Title: "Uporzadkowac pulpit",
                Content: "Przeniesc zrzuty ekranu do archiwum.",
                Tags: ["porzadek"],
                EmotionalValence: 0.0,
                Arousal: 0.2,
                ActivationFriction: "Low",
                RequiredEnergy: "Low",
                Urgency: "None",
                MicroStep: "Przenies 3 pliki z pulpitu do folderu archiwum.")
        ]);

    private static DecomposeLlmResponse BuildCalendarEventDecompose() =>
        new(
        [
            new DecomposedAtomDto(
                Kind: "Event",
                Title: "Przeglad architektury",
                Content: "Zaplanowac spotkanie przegladu architektury na jutro o 10:00 UTC.",
                Tags: ["kalendarz", "spotkanie"],
                EmotionalValence: 0.2,
                Arousal: 0.4,
                ActivationFriction: "Low",
                RequiredEnergy: "Medium",
                Urgency: "Deadline",
                DueAt: new DateTimeOffset(2026, 12, 9, 10, 0, 0, TimeSpan.Zero))
        ]);

    private static DecomposeLlmResponse BuildMetaRuleDecompose(
        string title,
        string content,
        string trigger,
        string instructions) =>
        new(
        [
            new DecomposedAtomDto(
                Kind: "MetaRule",
                Title: title,
                Content: content,
                Tags: ["regula", "spotkania"],
                RuleName: "Folder spotkan",
                RuleTrigger: trigger,
                RuleInstructions: instructions)
        ]);
}
