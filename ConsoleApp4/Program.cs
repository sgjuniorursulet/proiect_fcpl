using System;
using System.IO;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Text.Json;
using System.Linq;

// TODOs implemented:
// + Add platform of the messages into JSON
// + Add values (weights) to blacklist/whitelist words
// + Mark user as "Unknown" if profile not found

public class UserProfile
{
    public string Name { get; set; }
    public string RiskLevel { get; set; }
    public int SocialScore { get; set; }
    public Dictionary<string, int> FrequentWords { get; set; }
    public string Comment { get; set; }
    public string Platform { get; set; } 
}

public class ChatMessage
{
    public DateTime Timestamp;
    public string Sender;
    public string Message;
    public string Platform;
}

class Program
{
    static void Main()
    {
        Console.Write("Enter chat file name: ");
        string chatFile = Console.ReadLine();

        if (!File.Exists(chatFile))
        {
            Console.WriteLine("Chat file not found.");
            return;
        }

        var blacklist = LoadWeightedWords("blacklist.txt");
        var whitelist = LoadWeightedWords("whitelist.txt");

        var messages = LoadMessages(chatFile);
        var profiles = BuildUserProfiles(messages);

        Console.WriteLine("\nDetected users:");
        foreach (var p in profiles)
            Console.WriteLine($" - {p.Name}");

        Console.Write("\nEnter the name of the person you want to analyze: ");
        string targetName = Console.ReadLine();

        var profile = profiles.FirstOrDefault(p =>
            p.Name.Equals(targetName, StringComparison.OrdinalIgnoreCase));

        if (profile == null)
        {
            Console.WriteLine("Person not found. Generating UNKNOWN profile...");

            UserProfile unknown = new UserProfile
            {
                Name = targetName,
                RiskLevel = "Unknown",
                SocialScore = 0,
                FrequentWords = new Dictionary<string, int>(),
                Comment = "No data found",
                Platform = "Unknown"
            };

            SaveUserProfile(unknown);
            Console.WriteLine("Unknown profile created.");
            return;
        }

        Console.WriteLine($"\nProcessing {profile.Name}...");

        string combinedText = string.Join("\n", profile.Messages.Select(m => m.Message));

        var analysis = AnalyzeWords(combinedText, blacklist, whitelist);
        int score = CalculateScore(analysis, blacklist, whitelist);
        string risk = GetRiskLevel(score);

        string platform = profile.Messages
            .GroupBy(m => m.Platform)
            .OrderByDescending(g => g.Count())
            .First().Key;

        UserProfile user = new UserProfile()
        {
            Name = profile.Name,
            RiskLevel = risk,
            SocialScore = score,
            FrequentWords = analysis,
            Comment = "Background check",
            Platform = platform
        };

        SaveUserProfile(user);

        Console.WriteLine("\nCompleted. JSON file has been generated.");
    }

    

    private static List<ChatMessage> LoadMessages(string path)
    {
        var lines = File.ReadAllLines(path);
        var messages = new List<ChatMessage>();

        foreach (var line in lines)
        {
            if (string.IsNullOrWhiteSpace(line))
                continue;

            ChatMessage msg = ParseLine(line);
            if (msg != null)
                messages.Add(msg);
        }

        return messages;
    }

    private static ChatMessage ParseLine(string line)
    {
        // WhatsApp
        var whatsapp = Regex.Match(line,
            @"^\[(\d{2}\/\d{2}\/\d{4}), (\d{2}:\d{2})\] (.*?): (.*)$");
        if (whatsapp.Success)
        {
            return new ChatMessage
            {
                Timestamp = DateTime.Parse($"{whatsapp.Groups[1].Value} {whatsapp.Groups[2].Value}"),
                Sender = whatsapp.Groups[3].Value,
                Message = whatsapp.Groups[4].Value,
                Platform = "WhatsApp"
            };
        }

        // Messenger
        var messenger = Regex.Match(line,
            @"^(\d{2}\/\d{2}\/\d{4}) (\d{2}:\d{2}) - (.*?): (.*)$");
        if (messenger.Success)
        {
            return new ChatMessage
            {
                Timestamp = DateTime.Parse($"{messenger.Groups[1].Value} {messenger.Groups[2].Value}"),
                Sender = messenger.Groups[3].Value,
                Message = messenger.Groups[4].Value,
                Platform = "Messenger"
            };
        }

        // Discord
        var discord = Regex.Match(line,
            @"^(\d{4}-\d{2}-\d{2}) (\d{2}:\d{2}) \| (.*?): (.*)$");
        if (discord.Success)
        {
            return new ChatMessage
            {
                Timestamp = DateTime.Parse($"{discord.Groups[1].Value} {discord.Groups[2].Value}"),
                Sender = discord.Groups[3].Value,
                Message = discord.Groups[4].Value,
                Platform = "Discord"
            };
        }

        // Fallback
        var fallback = Regex.Match(line, @"^(.*?): (.*)$");
        if (fallback.Success)
        {
            return new ChatMessage
            {
                Timestamp = DateTime.Now,
                Sender = fallback.Groups[1].Value,
                Message = fallback.Groups[2].Value,
                Platform = "Unknown"
            };
        }

        return null;
    }


    public class TempProfile
    {
        public string Name;
        public List<ChatMessage> Messages = new List<ChatMessage>();
    }

    private static List<TempProfile> BuildUserProfiles(List<ChatMessage> messages)
    {
        var dict = new Dictionary<string, TempProfile>();

        foreach (var msg in messages)
        {
            if (!dict.ContainsKey(msg.Sender))
                dict[msg.Sender] = new TempProfile { Name = msg.Sender };

            dict[msg.Sender].Messages.Add(msg);
        }

        return dict.Values.ToList();
    }

 
    private static Dictionary<string, int> LoadWeightedWords(string fileName)
    {
        if (!File.Exists(fileName))
        {
            File.WriteAllText(fileName, "");
            return new Dictionary<string, int>();
        }

        var map = new Dictionary<string, int>();

        var lines = File.ReadAllLines(fileName);

        foreach (var line in lines)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;

            var parts = line.Split('=');

            string word = parts[0].Trim();
            int weight = (parts.Length > 1 && int.TryParse(parts[1], out int w)) ? w : 1;

            if (!map.ContainsKey(word))
                map[word] = weight;
        }

        return map;
    }

    

    static int CountOccurrences(string text, string word)
    {
        return Regex.Matches(text.ToLower(),
            @"\b" + Regex.Escape(word.ToLower()) + @"\b").Count;
    }

    static Dictionary<string, int> AnalyzeWords(string text,
        Dictionary<string, int> blackList, Dictionary<string, int> whiteList)
    {
        Dictionary<string, int> result = new Dictionary<string, int>();

        foreach (var entry in blackList)
            result[entry.Key] = CountOccurrences(text, entry.Key);

        foreach (var entry in whiteList)
            result[entry.Key] = CountOccurrences(text, entry.Key);

        return result;
    }

    static int CalculateScore(Dictionary<string, int> analysis,
        Dictionary<string, int> blacklist, Dictionary<string, int> whitelist)
    {
        int score = 100;

        foreach (var pair in analysis)
        {
            int count = pair.Value;

            if (blacklist.ContainsKey(pair.Key))
                score -= count * blacklist[pair.Key];

            if (whitelist.ContainsKey(pair.Key))
                score += count * whitelist[pair.Key];
        }

        return Math.Clamp(score, 0, 100);
    }

    static string GetRiskLevel(int score)
    {
        if (score >= 70) return "Low";
        if (score >= 40) return "Medium";
        return "High";
    }

    static void SaveUserProfile(UserProfile user)
    {
        string sanitized = string.Concat(user.Name.Split(Path.GetInvalidFileNameChars()));

        string json = JsonSerializer.Serialize(
            user, new JsonSerializerOptions { WriteIndented = true });

        File.WriteAllText($"{sanitized}.json", json);
        Console.WriteLine($"Saved: {sanitized}.json");
    }
}
