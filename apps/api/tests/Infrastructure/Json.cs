using System.Text.Json;
using System.Text.Json.Serialization;

namespace PersonalHealthRecords.Api.Tests.Infrastructure;

/// <summary>Serializer options matching the API's (string enums, web defaults).</summary>
public static class Json
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };
}
