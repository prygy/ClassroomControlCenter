namespace test1;

/// <summary>
/// Пользовательская команда, сохранённая в конфигурации CCC.
/// Скрипт хранится в библиотеке; сетевой запуск здесь не реализован.
/// </summary>
public sealed class CustomCommandConfig
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "Новая команда";
    public string Description { get; set; } = string.Empty;
    public string Script { get; set; } = string.Empty;
    public int TimeoutSeconds { get; set; } = 60;
    public string RunAs { get; set; } = "InteractiveUser";
    public int SortOrder { get; set; }

    public override string ToString() => Name;
}
