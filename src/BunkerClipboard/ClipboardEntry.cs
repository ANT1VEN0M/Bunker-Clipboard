using System.Text.Json.Serialization;

namespace BunkerClipboard;

public sealed class ClipboardEntry
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Text { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public bool Pinned { get; set; }

    [JsonIgnore]
    public string Preview
    {
        get
        {
            var value = Text.Replace("\r\n", " ").Replace('\n', ' ').Replace('\r', ' ').Trim();
            return value.Length > 180 ? value[..180] + "…" : value;
        }
    }

    [JsonIgnore]
    public string TimeLabel => CreatedAt.ToString("dd.MM HH:mm");

    [JsonIgnore]
    public string PinLabel => Pinned ? "📌 Закреплено" : "";
}
