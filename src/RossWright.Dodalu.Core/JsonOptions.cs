using System.Text.Json;
using System.Text.Json.Serialization;

namespace RossWright.Dodalu.Core;

public static class DodaluJsonOptions
{
    public static JsonSerializerOptions Create(bool indented)
    {
        return new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            WriteIndented = indented
        };
    }
}
