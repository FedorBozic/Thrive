using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using UnlockConstraints;

/// <summary>
///   Converter for <see cref="ConditionSet"/>
/// </summary>
public class ConditionSetConverter : JsonConverter
{
    public override bool CanRead => true;

    public override bool CanWrite => false;

    public override void WriteJson(JsonWriter writer, object? value, JsonSerializer serializer)
    {
        throw new NotSupportedException();
    }

    public override object ReadJson(JsonReader reader, Type objectType, object? existingValue,
        JsonSerializer serializer)
    {
        if (reader.TokenType != JsonToken.StartObject)
        {
            throw new JsonException("Unexpected data");
        }

        reader.Read();

        return new ConditionSet(ReadConditionSet(reader, serializer).ToArray());
    }

    public override bool CanConvert(Type objectType)
    {
        return objectType == typeof(ConditionSet);
    }

    private static IEnumerable<IUnlockCondition> ReadConditionSet(JsonReader reader, JsonSerializer serializer)
    {
        while (reader.TokenType != JsonToken.EndObject)
        {
            if (reader.TokenType != JsonToken.PropertyName)
                throw new JsonException("Expected property name");

            // Get the type from the key string

            var className = reader.Value as string ?? throw new JsonException("Expected string as key");

            var fullyQualifiedName = $"{nameof(UnlockConstraints)}.{className}";

            // When loading the registry types, the used serialization binder here allows using any type, but as we
            // use a namespace above, this should be perfectly safe
            var type = serializer.SerializationBinder.BindToType("Thrive", fullyQualifiedName) ??
                throw new JsonException("Invalid type");

            reader.Read();

            // A single condition or an array of the same type belongs to this AND group.
            // Separate objects in UnlockConditions are alternatives.
            if (reader.TokenType == JsonToken.StartArray)
            {
                reader.Read();
                if (reader.TokenType == JsonToken.EndArray)
                    throw new JsonException($"Empty condition array for {className}");

                while (reader.TokenType != JsonToken.EndArray)
                {
                    yield return ReadCondition(reader, serializer, type);
                    reader.Read();
                }
            }
            else
            {
                yield return ReadCondition(reader, serializer, type);
            }

            reader.Read();
        }
    }

    private static IUnlockCondition ReadCondition(JsonReader reader, JsonSerializer serializer, Type type)
    {
        if (reader.TokenType != JsonToken.StartObject)
            throw new JsonException("Expected an unlock condition object");

        return serializer.Deserialize(reader, type) as IUnlockCondition ??
            throw new JsonException("Expected object of type IUnlockCondition");
    }
}
