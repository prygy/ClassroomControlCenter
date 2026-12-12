namespace test1;

/// <summary>
/// Пользовательская команда, сохранённая в конфигурации CCC.
/// Скрипт хранится как текст и не выполняется самим модулем управления командами.
/// </summary>
public sealed class CustomCommandConfig
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "Новая команда";
    public string Description { get; set; } = string.Empty;
    public string Script { get; set; } = string.Empty;
    public int TimeoutSeconds { get; set; } = 60;
    public int SortOrder { get; set; }
}
