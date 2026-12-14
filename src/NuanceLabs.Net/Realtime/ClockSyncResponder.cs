using System.Text.Json.Nodes;

namespace NuanceLabs.Net.Realtime;

internal static class ClockSyncResponder
{
    public static JsonObject? CreatePong(JsonObject message, DateTimeOffset arrivedAt, TimeProvider time)
    {
        if (LiveJson.GetString(message, "type") != "clock_sync_ping")
        {
            return null;
        }

        return new JsonObject
        {
            ["type"] = "clock_sync_pong",
            ["seq"] = message["seq"]?.DeepClone(),
            ["t0"] = message["t0"]?.DeepClone(),
            ["t1"] = LiveJson.ToUnixSeconds(arrivedAt),
            ["t2"] = LiveJson.ToUnixSeconds(time.GetUtcNow()),
        };
    }
}
