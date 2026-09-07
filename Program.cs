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
                   s.id_tecnico_asignado, t.nombre_usuario AS nombre_tecnico,
                   s.fecha_asignacion, s.fecha_realizacion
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
                    FechaSolicitud = reader.GetDateTime(1).ToString("yyyy-MM-dd HH:mm"),
                    Descripcion = reader.GetString(2),
                    Estado = reader.GetString(3),
                    Prioridad = reader.GetString(4),
                    Categoria = reader.GetString(5),
                    AreaEquipo = reader.IsDBNull(6) ? "No especificada" : reader.GetString(6),
                    FechaProgramada = reader.IsDBNull(7) ? null : reader.GetDateTime(7).ToString("yyyy-MM-dd"),
                    Frecuencia = reader.IsDBNull(8) ? null : reader.GetString(8),
                    IdTecnicoAsignado = reader.IsDBNull(9) ? (int?)null : reader.GetInt32(9),
                    NombreTecnico = reader.IsDBNull(10) ? "Sin asignar" : reader.GetString(10),
                    FechaAsignacion = reader.IsDBNull(11) ? null : reader.GetDateTime(11).ToString("yyyy-MM-dd HH:mm"),
                    FechaRealizacion = reader.IsDBNull(12) ? null : reader.GetDateTime(12).ToString("yyyy-MM-dd HH:mm")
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
                   t.nombre_usuario AS nombre_tecnico, s.nota_resolucion,
                   s.fecha_asignacion, s.fecha_realizacion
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
                    FechaSolicitud = reader.GetDateTime(1).ToString("yyyy-MM-dd HH:mm"),
                    Descripcion = reader.GetString(2),
                    Estado = reader.GetString(3),
                    Prioridad = reader.GetString(4),
                    Categoria = reader.GetString(5),
                    AreaEquipo = reader.IsDBNull(6) ? "No especificada" : reader.GetString(6),
                    FechaProgramada = reader.IsDBNull(7) ? null : reader.GetDateTime(7).ToString("yyyy-MM-dd"),
                    Frecuencia = reader.IsDBNull(8) ? null : reader.GetString(8),
                    NombreTecnico = reader.IsDBNull(9) ? "Sin asignar" : reader.GetString(9),
                    NotaResolucion = reader.IsDBNull(10) ? "Sin observaciones" : reader.GetString(10),
                    FechaAsignacion = reader.IsDBNull(11) ? null : reader.GetDateTime(11).ToString("yyyy-MM-dd HH:mm"),
                    FechaRealizacion = reader.IsDBNull(12) ? null : reader.GetDateTime(12).ToString("yyyy-MM-dd HH:mm")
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
                { Value = (object?)dto.IdTecnicoAsignado ?? 1 });

            var idGenerado = await command.ExecuteScalarAsync();

            return Results.Created($"/solicitudes/{idGenerado}", new { Id = idGenerado, Mensaje = "Solicitud creada con éxito." });
        }
    }
});

// 4. Actualizar estado, registrar marcas de tiempo y recurrencia en preventivos
app.MapPut("/solicitudes/{id}/estado", async (int id, ActualizarEstadoDto dto) =>
{
    using (var connection = new NpgsqlConnection(connectionString))
    {
        await connection.OpenAsync();

        // Obtener datos actuales de la solicitud
        string selectQuery = @"
            SELECT id_solicitud, fecha_solicitud, fecha_asignacion, descripcion, prioridad,
                   categoria, id_area_equipo, fecha_programada, frecuencia, id_tecnico_asignado
            FROM solicitud
            WHERE id_solicitud = @id;";

        DateTime? fechaSolicitud = null;
        DateTime? fechaAsignacion = null;
        string? descripcion = null;
        string? prioridad = null;
        string? categoria = null;
        int? idAreaEquipo = null;
        DateTime? fechaProgramada = null;
        string? frecuencia = null;
        int? idTecnicoAsignado = null;

        using (var selCmd = new NpgsqlCommand(selectQuery, connection))
        {
            selCmd.Parameters.AddWithValue("@id", id);
            using (var reader = await selCmd.ExecuteReaderAsync())
            {
                if (!await reader.ReadAsync())
                    return Results.NotFound(new { Mensaje = "Solicitud no encontrada." });

                fechaSolicitud = reader.IsDBNull(1) ? DateTime.Now : reader.GetDateTime(1);
                fechaAsignacion = reader.IsDBNull(2) ? (DateTime?)null : reader.GetDateTime(2);
                descripcion = reader.GetString(3);
                prioridad = reader.GetString(4);
                categoria = reader.GetString(5);
                idAreaEquipo = reader.IsDBNull(6) ? (int?)null : reader.GetInt32(6);
                fechaProgramada = reader.IsDBNull(7) ? (DateTime?)null : reader.GetDateTime(7);
                frecuencia = reader.IsDBNull(8) ? null : reader.GetString(8);
                idTecnicoAsignado = reader.IsDBNull(9) ? (int?)null : reader.GetInt32(9);
            }
        }

        if (dto.NuevoEstado == "En Proceso")
        {
            // Registrar fecha de inicio / aceptación si aún no la tenía
            string updateQuery = @"
                UPDATE solicitud 
                SET estado = 'En Proceso', 
                    fecha_asignacion = COALESCE(fecha_asignacion, CURRENT_TIMESTAMP)
                WHERE id_solicitud = @id;";

            using (var cmd = new NpgsqlCommand(updateQuery, connection))
            {
                cmd.Parameters.AddWithValue("@id", id);
                await cmd.ExecuteNonQueryAsync();
            }

            return Results.Ok(new { Mensaje = $"Solicitud #{id} marcada En Proceso." });
        }
        else if (dto.NuevoEstado == "Cerrado")
        {
            bool esPreventivoRecurrente = categoria == "Preventivo" &&
                                          !string.IsNullOrWhiteSpace(frecuencia) &&
                                          !frecuencia.Equals("Única vez", StringComparison.OrdinalIgnoreCase) &&
                                          !frecuencia.Equals("Unica vez", StringComparison.OrdinalIgnoreCase);

            if (esPreventivoRecurrente)
            {
                // A) Guardar en bitácora/historial la realización completada
                string insertHistorial = @"
                    INSERT INTO solicitud (
                        fecha_solicitud, fecha_asignacion, fecha_realizacion, descripcion,
                        estado, prioridad, riesgo_seguridad, categoria, tipo_servicio,
                        id_area_equipo, fecha_programada, frecuencia, id_tecnico_asignado, nota_resolucion
                    )
                    VALUES (
                        @fecha_solicitud, COALESCE(@fecha_asignacion, CURRENT_TIMESTAMP), CURRENT_TIMESTAMP, @descripcion,
                        'Cerrado', @prioridad, 'No', 'Preventivo', 'Interno',
                        @id_area_equipo, @fecha_programada, @frecuencia, @id_tecnico_asignado, @nota_resolucion
                    );";

                using (var cmdHist = new NpgsqlCommand(insertHistorial, connection))
                {
                    cmdHist.Parameters.Add(new NpgsqlParameter("@fecha_solicitud", NpgsqlTypes.NpgsqlDbType.Timestamp) 
                        { Value = (object?)fechaSolicitud ?? DateTime.Now });
                    cmdHist.Parameters.Add(new NpgsqlParameter("@fecha_asignacion", NpgsqlTypes.NpgsqlDbType.Timestamp) 
                        { Value = (object?)fechaAsignacion ?? DateTime.Now });
                    cmdHist.Parameters.AddWithValue("@descripcion", descripcion ?? "Mantenimiento Preventivo");
                    cmdHist.Parameters.AddWithValue("@prioridad", prioridad ?? "Media");
                    cmdHist.Parameters.Add(new NpgsqlParameter("@id_area_equipo", NpgsqlTypes.NpgsqlDbType.Integer) 
                        { Value = (object?)idAreaEquipo ?? DBNull.Value });
                    cmdHist.Parameters.Add(new NpgsqlParameter("@fecha_programada", NpgsqlTypes.NpgsqlDbType.Date) 
                        { Value = (object?)fechaProgramada ?? DBNull.Value });
                    cmdHist.Parameters.Add(new NpgsqlParameter("@frecuencia", NpgsqlTypes.NpgsqlDbType.Varchar) 
                        { Value = (object?)frecuencia ?? DBNull.Value });
                    cmdHist.Parameters.Add(new NpgsqlParameter("@id_tecnico_asignado", NpgsqlTypes.NpgsqlDbType.Integer) 
                        { Value = (object?)idTecnicoAsignado ?? 1 });
                    cmdHist.Parameters.Add(new NpgsqlParameter("@nota_resolucion", NpgsqlTypes.NpgsqlDbType.Text) 
                        { Value = (object?)dto.NotaResolucion ?? "Concluido" });
                    await cmdHist.ExecuteNonQueryAsync();
                }

                // B) Calcular la próxima fecha programada y mantener la tarea activa en Pendiente
                DateTime baseDate = fechaProgramada ?? DateTime.Today;
                DateTime proximaFecha = ProgramHelper.CalcularSiguienteFecha(baseDate, frecuencia);
                while (proximaFecha <= DateTime.Today)
                {
                    proximaFecha = ProgramHelper.CalcularSiguienteFecha(proximaFecha, frecuencia);
                }

                string updateRecurrente = @"
                    UPDATE solicitud
                    SET estado = 'Pendiente',
                        fecha_programada = @proxima_fecha,
                        fecha_asignacion = NULL,
                        fecha_realizacion = NULL,
                        nota_resolucion = NULL
                    WHERE id_solicitud = @id;";

                using (var cmdUpdate = new NpgsqlCommand(updateRecurrente, connection))
                {
                    cmdUpdate.Parameters.AddWithValue("@id", id);
                    cmdUpdate.Parameters.Add(new NpgsqlParameter("@proxima_fecha", NpgsqlTypes.NpgsqlDbType.Date) { Value = proximaFecha });
                    await cmdUpdate.ExecuteNonQueryAsync();
                }

                return Results.Ok(new { 
                    Mensaje = $"Mantenimiento preventivo completado. Se reprogramó para el {proximaFecha:yyyy-MM-dd}.",
                    ProximaFecha = proximaFecha.ToString("yyyy-MM-dd")
                });
            }
            else
            {
                // Tarea correctiva o preventivo no recurrente: se cierra definitivamente
                string updateCierre = @"
                    UPDATE solicitud 
                    SET estado = 'Cerrado', 
                        fecha_realizacion = CURRENT_TIMESTAMP,
                        nota_resolucion = COALESCE(@nota_resolucion, nota_resolucion)
                    WHERE id_solicitud = @id;";

                using (var cmd = new NpgsqlCommand(updateCierre, connection))
                {
                    cmd.Parameters.AddWithValue("@id", id);
                    cmd.Parameters.Add(new NpgsqlParameter("@nota_resolucion", NpgsqlTypes.NpgsqlDbType.Text) 
                        { Value = (object?)dto.NotaResolucion ?? DBNull.Value });
                    await cmd.ExecuteNonQueryAsync();
                }

                return Results.Ok(new { Mensaje = $"Solicitud #{id} cerrada correctamente." });
            }
        }
        else
        {
            // Otros cambios de estado
            string updateQuery = @"
                UPDATE solicitud 
                SET estado = @estado, 
                    nota_resolucion = COALESCE(@nota_resolucion, nota_resolucion)
                WHERE id_solicitud = @id;";

            using (var cmd = new NpgsqlCommand(updateQuery, connection))
            {
                cmd.Parameters.AddWithValue("@id", id);
                cmd.Parameters.AddWithValue("@estado", dto.NuevoEstado);
                cmd.Parameters.Add(new NpgsqlParameter("@nota_resolucion", NpgsqlTypes.NpgsqlDbType.Text) 
                    { Value = (object?)dto.NotaResolucion ?? DBNull.Value });
                await cmd.ExecuteNonQueryAsync();
            }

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

public static class ProgramHelper
{
    public static DateTime CalcularSiguienteFecha(DateTime fechaBase, string? frecuencia)
    {
        if (string.IsNullOrWhiteSpace(frecuencia))
            return fechaBase.AddMonths(1);

        string f = frecuencia.ToLowerInvariant();
        if (f.Contains("semanal") || f.Contains("semana"))
            return fechaBase.AddDays(7);
        if (f.Contains("quincenal"))
            return fechaBase.AddDays(15);
        if (f.Contains("cuatrimestral") || f.Contains("4 mes") || f.Contains("cuatro mes"))
            return fechaBase.AddMonths(4);
        if (f.Contains("trimestral") || f.Contains("3 mes") || f.Contains("tres mes"))
            return fechaBase.AddMonths(3);
        if (f.Contains("bimestral") || f.Contains("2 mes") || f.Contains("dos mes"))
            return fechaBase.AddMonths(2);
        if (f.Contains("semestral") || f.Contains("6 mes") || f.Contains("seis mes"))
            return fechaBase.AddMonths(6);
        if (f.Contains("anual") || f.Contains("año"))
            return fechaBase.AddYears(1);
        if (f.Contains("mensual") || f.Contains("1 mes") || f.Contains("un mes"))
            return fechaBase.AddMonths(1);

        return fechaBase.AddMonths(1);
    }
}