using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace RepoAuditor.Cli.Tests;

/// <summary>
/// Validates the keywords that results.schema.json uses. An unknown keyword is an error, so the schema
/// cannot gain a rule that is silently not checked.
/// </summary>
public static class SchemaValidator
{
    public static IReadOnlyList<string> Validate(JsonElement schema, JsonElement value)
    {
        var errors = new List<string>();
        Check(schema, value, "$", errors);
        return errors;
    }

    private static void Check(JsonElement schema, JsonElement value, string path, List<string> errors)
    {
        foreach (var keyword in schema.EnumerateObject())
        {
            switch (keyword.Name)
            {
                case "$schema" or "title" or "description" or "required" or "properties":
                    break;
                case "type":
                    var allowed = keyword.Value.ValueKind == JsonValueKind.Array
                        ? keyword.Value.EnumerateArray().Select(t => t.GetString()!).ToList()
                        : [keyword.Value.GetString()!];
                    if (!allowed.Any(t => IsType(t, value)))
                    {
                        errors.Add($"{path}: expected {string.Join(" or ", allowed)}, found {value.ValueKind}");
                    }

                    break;
                case "const":
                    if (!JsonElement.DeepEquals(keyword.Value, value))
                    {
                        errors.Add($"{path}: must be {keyword.Value}");
                    }

                    break;
                case "enum":
                    if (!keyword.Value.EnumerateArray().Any(o => JsonElement.DeepEquals(o, value)))
                    {
                        errors.Add($"{path}: {value} is not one of the allowed values");
                    }

                    break;
                case "minimum":
                    if (value.ValueKind == JsonValueKind.Number && value.GetDecimal() < keyword.Value.GetDecimal())
                    {
                        errors.Add($"{path}: below {keyword.Value}");
                    }

                    break;
                case "maximum":
                    if (value.ValueKind == JsonValueKind.Number && value.GetDecimal() > keyword.Value.GetDecimal())
                    {
                        errors.Add($"{path}: above {keyword.Value}");
                    }

                    break;
                case "maxItems":
                    if (value.ValueKind == JsonValueKind.Array && value.GetArrayLength() > keyword.Value.GetInt32())
                    {
                        errors.Add($"{path}: too many items");
                    }

                    break;
                case "maxLength":
                    if (value.ValueKind == JsonValueKind.String && value.GetString()!.Length > keyword.Value.GetInt32())
                    {
                        errors.Add($"{path}: too long");
                    }

                    break;
                case "minLength":
                    if (value.ValueKind == JsonValueKind.String && value.GetString()!.Length < keyword.Value.GetInt32())
                    {
                        errors.Add($"{path}: too short");
                    }

                    break;
                case "pattern":
                    if (value.ValueKind == JsonValueKind.String && !Regex.IsMatch(value.GetString()!, keyword.Value.GetString()!))
                    {
                        errors.Add($"{path}: does not match {keyword.Value}");
                    }

                    break;
                case "format" when keyword.Value.GetString() == "date-time":
                    if (value.ValueKind == JsonValueKind.String
                        && !DateTimeOffset.TryParse(value.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
                    {
                        errors.Add($"{path}: not a date and time");
                    }

                    break;
                case "items":
                    if (value.ValueKind == JsonValueKind.Array)
                    {
                        var index = 0;
                        foreach (var item in value.EnumerateArray())
                        {
                            Check(keyword.Value, item, $"{path}[{index++}]", errors);
                        }
                    }

                    break;
                case "additionalProperties":
                    if (value.ValueKind == JsonValueKind.Object)
                    {
                        var known = schema.TryGetProperty("properties", out var declared);
                        foreach (var property in value.EnumerateObject().Where(p => !known || !declared.TryGetProperty(p.Name, out _)))
                        {
                            if (keyword.Value.ValueKind == JsonValueKind.False)
                            {
                                errors.Add($"{path}: unknown property {property.Name}");
                            }
                            else
                            {
                                Check(keyword.Value, property.Value, $"{path}.{property.Name}", errors);
                            }
                        }
                    }

                    break;
                default:
                    errors.Add($"{path}: the validator does not support the keyword {keyword.Name}");
                    break;
            }
        }

        if (value.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        if (schema.TryGetProperty("required", out var required))
        {
            errors.AddRange(required.EnumerateArray()
                .Where(r => !value.TryGetProperty(r.GetString()!, out _))
                .Select(r => $"{path}: missing {r.GetString()}"));
        }

        if (schema.TryGetProperty("properties", out var properties))
        {
            foreach (var property in value.EnumerateObject())
            {
                if (properties.TryGetProperty(property.Name, out var propertySchema))
                {
                    Check(propertySchema, property.Value, $"{path}.{property.Name}", errors);
                }
            }
        }
    }

    private static bool IsType(string type, JsonElement value) => type switch
    {
        "object" => value.ValueKind == JsonValueKind.Object,
        "array" => value.ValueKind == JsonValueKind.Array,
        "string" => value.ValueKind == JsonValueKind.String,
        "number" => value.ValueKind == JsonValueKind.Number,
        "integer" => value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out _),
        "boolean" => value.ValueKind is JsonValueKind.True or JsonValueKind.False,
        "null" => value.ValueKind == JsonValueKind.Null,
        _ => false,
    };
}
