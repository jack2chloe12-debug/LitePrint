namespace LitePrint.Core;

/// <summary>导入/读取阶段的用户可读错误（消息直接展示给用户）。</summary>
public sealed class ImportException : Exception
{
    public ImportException(string message) : base(message) { }
    public ImportException(string message, Exception inner) : base(message, inner) { }
}
