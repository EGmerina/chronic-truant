using System.Text.Json.Serialization;

namespace ChronicTruant.History;

/// <summary>Предметы; в HTTP-запросах передаются строками ("Calculus"), а не числами.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<Subject>))]
public enum Subject
{
    Calculus,           // Матанализ
    LinearAlgebra,      // Линейная алгебра
    DiscreteMath,       // Дискретная математика
    Programming,        // Программирование
    Physics,            // Физика
    English             // Английский язык
}
