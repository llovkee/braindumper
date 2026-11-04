using System.Net.Http.Json;
using Domain;

// Klient utrzymywany jako Singleton dla wydajności portów TCP
using var httpClient = new HttpClient();
httpClient.BaseAddress = new Uri("http://localhost:5000");

Console.WriteLine("=== braindumper ===");
Console.WriteLine("Wpisz strumień myśli i wciśnij ENTER. Wpisz 'exit' aby wyjść.\n");

while (true)
{
    Console.Write("> ");
    var input = Console.ReadLine();

    if (string.IsNullOrWhiteSpace(input)) continue;
    if (input.ToLower() == "exit") break;

    var payload = new BrainDumpRequest(input, DateTime.Now);

    try
    {
        // Zrzut asynchroniczny - zwalniamy wątek UI (tu: konsoli) natychmiast
        var response = await httpClient.PostAsJsonAsync("/api/flush", payload);
        
        if (response.IsSuccessStatusCode)
        {
            Console.WriteLine("[V] Zrzucono do pamięci trwałej.\n");
        }
        else
        {
            Console.WriteLine("[X] Błąd kompilatora myśli.\n");
        }
    }
    catch (Exception ex)
    {
        Console.WriteLine($"[X] Brak połączenia z demonem: {ex.Message}\n");
    }
}