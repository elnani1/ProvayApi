using Npgsql;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddCors(options =>
{
    options.AddPolicy("PermitirFrontend", policy =>
    {
        policy.AllowAnyOrigin()
              .AllowAnyMethod()
              .AllowAnyHeader();
    });
});

var app = builder.Build();
app.UseCors("PermitirFrontend");

string connectionString = app.Configuration.GetConnectionString("PostgresConnection")!;

// 1. Obtener solicitudes activas (Pendiente y En Proceso)
app.MapGet("/solicitudes/activas", async () =>
{
    var solicitudes = new List<object>();

    using (var connection = new NpgsqlConnection(connectionString))
    {
        await connection.OpenAsync();

        string query = @"
            SELECT s.id_solicitud, s.fecha_solicitud, s.descripcion, s.estado, s.prioridad, 
                   s.categoria, a.nombre_area, s.fecha_programada, s.frecuencia, 
                   s.id_tecnico_asignado, t.nombre_usuario AS nombre_tecnico
            FROM solicitud s
            LEFT JOIN area a ON s.id_area_equipo = a.id_area
            LEFT JOIN usuario t ON s.id_tecnico_asignado = t.id_usuario
            WHERE s.estado IN ('Pendiente', 'En Proceso')
            ORDER BY s.id_solicitud DESC;";

        using (var command = new NpgsqlCommand(query, connection))
        using (var reader = await command.ExecuteReaderAsync())
        {
            while (await reader.ReadAsync())
            {
                solicitudes.Add(new
                {
                    Id = reader.GetInt32(0),
                    FechaSolicitud = reader.GetDateTime(1).ToString("yyyy-MM-dd"),
                    Descripcion = reader.GetString(2),
                    Estado = reader.GetString(3),
                    Prioridad = reader.GetString(4),
                    Categoria = reader.GetString(5),
                    AreaEquipo = reader.IsDBNull(6) ? "No especificada" : reader.GetString(6),
                    FechaProgramada = reader.IsDBNull(7) ? null : reader.GetDateTime(7).ToString("yyyy-MM-dd"),
                    Frecuencia = reader.IsDBNull(8) ? null : reader.GetString(8),
                    IdTecnicoAsignado = reader.IsDBNull(9) ? (int?)null : reader.GetInt32(9),
                    NombreTecnico = reader.IsDBNull(10) ? "Sin asignar" : reader.GetString(10)
                });
            }
        }
    }

    return Results.Ok(solicitudes);
});

// 2. Historial de solicitudes cerradas con notas de resolución
app.MapGet("/solicitudes/historial", async () =>
{
    var solicitudes = new List<object>();

    using (var connection = new NpgsqlConnection(connectionString))
    {
        await connection.OpenAsync();

        string query = @"
            SELECT s.id_solicitud, s.fecha_solicitud, s.descripcion, s.estado, s.prioridad, 
                   s.categoria, a.nombre_area, s.fecha_programada, s.frecuencia, 
                   t.nombre_usuario AS nombre_tecnico, s.nota_resolucion
            FROM solicitud s
            LEFT JOIN area a ON s.id_area_equipo = a.id_area
            LEFT JOIN usuario t ON s.id_tecnico_asignado = t.id_usuario
            WHERE s.estado = 'Cerrado'
            ORDER BY s.id_solicitud DESC;";

        using (var command = new NpgsqlCommand(query, connection))
        using (var reader = await command.ExecuteReaderAsync())
        {
            while (await reader.ReadAsync())
            {
                solicitudes.Add(new
                {
                    Id = reader.GetInt32(0),
                    FechaSolicitud = reader.GetDateTime(1).ToString("yyyy-MM-dd"),
                    Descripcion = reader.GetString(2),
                    Estado = reader.GetString(3),
                    Prioridad = reader.GetString(4),
                    Categoria = reader.GetString(5),
                    AreaEquipo = reader.IsDBNull(6) ? "No especificada" : reader.GetString(6),
                    FechaProgramada = reader.IsDBNull(7) ? null : reader.GetDateTime(7).ToString("yyyy-MM-dd"),
                    Frecuencia = reader.IsDBNull(8) ? null : reader.GetString(8),
                    NombreTecnico = reader.IsDBNull(9) ? "Sin asignar" : reader.GetString(9),
                    NotaResolucion = reader.IsDBNull(10) ? "Sin observaciones" : reader.GetString(10)
                });
            }
        }
    }

    return Results.Ok(solicitudes);
});

// 3. Crear solicitud (Formulario simplificado)
app.MapPost("/solicitudes", async (CrearSolicitudDto dto) =>
{
    using (var connection = new NpgsqlConnection(connectionString))
    {
        await connection.OpenAsync();

        string query = @"
            INSERT INTO solicitud (
                fecha_solicitud, descripcion, estado, prioridad, 
                categoria, tipo_servicio, riesgo_seguridad,
                id_area_equipo, fecha_programada, frecuencia, id_tecnico_asignado
            )
            VALUES (
                @fecha_solicitud, @descripcion, @estado, @prioridad, 
                @categoria, 'Interno', 'No',
                @id_area_equipo, @fecha_programada, @frecuencia, @id_tecnico_asignado
            )
            RETURNING id_solicitud;";

        using (var command = new NpgsqlCommand(query, connection))
        {
            command.Parameters.AddWithValue("@fecha_solicitud", DateTime.Now);
            command.Parameters.AddWithValue("@descripcion", dto.Descripcion);
            command.Parameters.AddWithValue("@estado", dto.Estado ?? "Pendiente");
            command.Parameters.AddWithValue("@prioridad", dto.Prioridad);
            command.Parameters.AddWithValue("@categoria", dto.Categoria);

            command.Parameters.Add(new NpgsqlParameter("@id_area_equipo", NpgsqlTypes.NpgsqlDbType.Integer) 
                { Value = (object?)dto.IdAreaEquipo ?? DBNull.Value });

            command.Parameters.Add(new NpgsqlParameter("@fecha_programada", NpgsqlTypes.NpgsqlDbType.Date) 
                { Value = (object?)dto.FechaProgramada ?? DBNull.Value });

            command.Parameters.Add(new NpgsqlParameter("@frecuencia", NpgsqlTypes.NpgsqlDbType.Varchar) 
                { Value = (object?)dto.Frecuencia ?? DBNull.Value });

            command.Parameters.Add(new NpgsqlParameter("@id_tecnico_asignado", NpgsqlTypes.NpgsqlDbType.Integer) 
                { Value = (object?)dto.IdTecnicoAsignado ?? DBNull.Value });

            var idGenerado = await command.ExecuteScalarAsync();

            return Results.Created($"/solicitudes/{idGenerado}", new { Id = idGenerado, Mensaje = "Solicitud creada con éxito." });
        }
    }
});

// 4. Actualizar estado y registrar notas de resolución
app.MapPut("/solicitudes/{id}/estado", async (int id, ActualizarEstadoDto dto) =>
{
    using (var connection = new NpgsqlConnection(connectionString))
    {
        await connection.OpenAsync();

        string query = @"
            UPDATE solicitud 
            SET estado = @estado, 
                nota_resolucion = COALESCE(@nota_resolucion, nota_resolucion)
            WHERE id_solicitud = @id;";

        using (var command = new NpgsqlCommand(query, connection))
        {
            command.Parameters.AddWithValue("@estado", dto.NuevoEstado);
            command.Parameters.Add(new NpgsqlParameter("@nota_resolucion", NpgsqlTypes.NpgsqlDbType.Text) 
                { Value = (object?)dto.NotaResolucion ?? DBNull.Value });
            command.Parameters.AddWithValue("@id", id);

            int filasAfectadas = await command.ExecuteNonQueryAsync();

            if (filasAfectadas == 0)
                return Results.NotFound(new { Mensaje = "Solicitud no encontrada." });

            return Results.Ok(new { Mensaje = $"Solicitud #{id} actualizada a {dto.NuevoEstado}" });
        }
    }
});

// Endpoint para editar campos de una solicitud
app.MapPut("/solicitudes/{id}", async (int id, EditarSolicitudDto dto) =>
{
    using (var connection = new NpgsqlConnection(connectionString))
    {
        await connection.OpenAsync();

        string query = @"
            UPDATE solicitud 
            SET descripcion = @descripcion,
                prioridad = @prioridad,
                categoria = @categoria,
                id_area_equipo = @id_area_equipo,
                id_tecnico_asignado = @id_tecnico_asignado,
                fecha_programada = @fecha_programada,
                frecuencia = @frecuencia
            WHERE id_solicitud = @id;";

        using (var command = new NpgsqlCommand(query, connection))
        {
            command.Parameters.AddWithValue("@id", id);
            command.Parameters.AddWithValue("@descripcion", dto.Descripcion);
            command.Parameters.AddWithValue("@prioridad", dto.Prioridad);
            command.Parameters.AddWithValue("@categoria", dto.Categoria);

            command.Parameters.Add(new NpgsqlParameter("@id_area_equipo", NpgsqlTypes.NpgsqlDbType.Integer) 
                { Value = (object?)dto.IdAreaEquipo ?? DBNull.Value });

            command.Parameters.Add(new NpgsqlParameter("@id_tecnico_asignado", NpgsqlTypes.NpgsqlDbType.Integer) 
                { Value = (object?)dto.IdTecnicoAsignado ?? DBNull.Value });

            command.Parameters.Add(new NpgsqlParameter("@fecha_programada", NpgsqlTypes.NpgsqlDbType.Date) 
                { Value = (object?)dto.FechaProgramada ?? DBNull.Value });

            command.Parameters.Add(new NpgsqlParameter("@frecuencia", NpgsqlTypes.NpgsqlDbType.Varchar) 
                { Value = (object?)dto.Frecuencia ?? DBNull.Value });

            int filas = await command.ExecuteNonQueryAsync();
            if (filas == 0) return Results.NotFound(new { Mensaje = "Solicitud no encontrada." });

            return Results.Ok(new { Mensaje = $"Solicitud #{id} actualizada con éxito." });
        }
    }
});

// Endpoint para eliminar una solicitud
app.MapDelete("/solicitudes/{id}", async (int id) =>
{
    using (var connection = new NpgsqlConnection(connectionString))
    {
        await connection.OpenAsync();

        string query = "DELETE FROM solicitud WHERE id_solicitud = @id;";

        using (var command = new NpgsqlCommand(query, connection))
        {
            command.Parameters.AddWithValue("@id", id);
            int filas = await command.ExecuteNonQueryAsync();

            if (filas == 0) return Results.NotFound(new { Mensaje = "Solicitud no encontrada." });

            return Results.Ok(new { Mensaje = $"Solicitud #{id} eliminada correctamente." });
        }
    }
});

app.Run();

public record CrearSolicitudDto(
    string Descripcion,
    string Prioridad,
    string Categoria,
    string? Estado,
    int? IdAreaEquipo,
    DateTime? FechaProgramada,
    string? Frecuencia,
    int? IdTecnicoAsignado
);

public record EditarSolicitudDto(
    string Descripcion,
    string Prioridad,
    string Categoria,
    int? IdAreaEquipo,
    int? IdTecnicoAsignado,
    DateTime? FechaProgramada,
    string? Frecuencia
);

public record ActualizarEstadoDto(string NuevoEstado, string? NotaResolucion = null);