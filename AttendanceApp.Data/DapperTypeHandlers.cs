using Dapper;
using System.Data;

namespace AttendanceApp.Data;

/// <summary>
/// Register once at startup so Dapper can map SQLite TEXT columns
/// to DateOnly / DateOnly? properties on our entities.
/// </summary>
public static class DapperTypeHandlers
{
    public static void Register()
    {
        SqlMapper.AddTypeHandler(new DateOnlyHandler());
        SqlMapper.AddTypeHandler(new NullableDateOnlyHandler());
    }

    private class DateOnlyHandler : SqlMapper.TypeHandler<DateOnly>
    {
        public override void SetValue(IDbDataParameter parameter, DateOnly value)
            => parameter.Value = value.ToString("yyyy-MM-dd");

        public override DateOnly Parse(object value)
            => DateOnly.ParseExact(value.ToString()!, "yyyy-MM-dd");
    }

    private class NullableDateOnlyHandler : SqlMapper.TypeHandler<DateOnly?>
    {
        public override void SetValue(IDbDataParameter parameter, DateOnly? value)
            => parameter.Value = value.HasValue ? value.Value.ToString("yyyy-MM-dd") : DBNull.Value;

        public override DateOnly? Parse(object value)
            => value == null || value is DBNull
                ? null
                : DateOnly.ParseExact(value.ToString()!, "yyyy-MM-dd");
    }
}
