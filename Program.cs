using Npgsql;

var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

string connectionString = app.Configuration.GetConnectionString("PostgresConnection")!;

app.MapGet("/usuarios", async () =>
{
    var Usuarios = new List<object>();

    using (var connection = new NpgsqlConnection(connectionString))
    {
        await connection.OpenAsync();
        
        using (var command = new NpgsqlCommand("SELECT id_usuario, nombre_usuario FROM usuario;", connection))
        using (var reader = await command.ExecuteReaderAsync())
        {
            while (await reader.ReadAsync())
            {
                Usuarios.Add(new
                {
                    Id = reader.GetInt32(0),
                    Nombre = reader.GetString(1)
                });
            }
        }
    }

    return Results.Ok(Usuarios);
});

app.MapGet("/solicitudes/activas", async () =>
{
    var solicitudes = new List<object>();

    using (var connection = new NpgsqlConnection(connectionString))
    {
        await connection.OpenAsync();

        string query = @"
            SELECT s.id_solicitud, s.fecha_solicitud, s.descripcion, s.estado, s.prioridad, 
                   s.riesgo_seguridad, s.categoria, s.tipo_servicio, u.nombre_usuario, a.nombre_area
            FROM solicitud s
            LEFT JOIN usuario u ON s.id_usuario_reporta = u.id_usuario
            LEFT JOIN area a ON s.id_area_equipo = a.id_area
            WHERE s.estado IN ('Pendiente', 'En Proceso')
            ORDER BY s.fecha_solicitud DESC;";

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
                    RiesgoSeguridad = reader.GetString(5),
                    Categoria = reader.GetString(6),
                    TipoServicio = reader.GetString(7),
                    UsuarioReporta = reader.IsDBNull(8) ? "Anónimo" : reader.GetString(8),
                    AreaEquipo = reader.IsDBNull(9) ? "No especificada" : reader.GetString(9)
                });
            }
        }
    }

    return Results.Ok(solicitudes);
});

app.MapPost("/solicitudes", async (CrearSolicitudDto dto) =>
{
    using (var connection = new NpgsqlConnection(connectionString))
    {
        await connection.OpenAsync();

        string query = @"
            INSERT INTO solicitud (fecha_solicitud, descripcion, estado, prioridad, riesgo_seguridad, categoria, tipo_servicio, id_usuario_reporta, id_area_equipo)
            VALUES (@fecha_solicitud, @descripcion, @estado, @prioridad, @riesgo_seguridad, @categoria, @tipo_servicio, @id_usuario_reporta, @id_area_equipo)
            RETURNING id_solicitud;";

        using (var command = new NpgsqlCommand(query, connection))
        {
            command.Parameters.AddWithValue("@fecha_solicitud", DateTime.Now);
            command.Parameters.AddWithValue("@descripcion", dto.Descripcion);
            command.Parameters.AddWithValue("@estado", dto.Estado ?? "Pendiente");
            command.Parameters.AddWithValue("@prioridad", dto.Prioridad);
            command.Parameters.AddWithValue("@riesgo_seguridad", dto.RiesgoSeguridad);
            command.Parameters.AddWithValue("@categoria", dto.Categoria);
            command.Parameters.AddWithValue("@tipo_servicio", dto.TipoServicio);
            command.Parameters.AddWithValue("@id_usuario_reporta", dto.IdUsuarioReporta ?? (object)DBNull.Value);
            command.Parameters.AddWithValue("@id_area_equipo", dto.IdAreaEquipo ?? (object)DBNull.Value);

            var idGenerado = await command.ExecuteScalarAsync();

            return Results.Created($"/solicitudes/{idGenerado}", new { Id = idGenerado, Mensaje = "Solicitud creada con éxito." }); //Ejecuta y devuelve el id generado por el Serial de Postgres
        }
    }
});

app.MapPut("/solicitudes/{id}/estado", async (int id, ActualizarEstadoDto dto) =>
{
    using (var connection = new NpgsqlConnection(connectionString))
    {
        await connection.OpenAsync();

        string query = "UPDATE solicitud SET estado = @estado WHERE id_solicitud = @id";

        using (var command = new NpgsqlCommand(query, connection))
        {
            command.Parameters.AddWithValue("@estado", dto.NuevoEstado);
            command.Parameters.AddWithValue("@id", id);

            int filasAfectadas = await command.ExecuteNonQueryAsync();

            if(filasAfectadas == 0)
            {
                return Results.NotFound(new { Mensaje = "Solicitud no encontrada." });
            }

            return Results.Ok(new { Mensaje = $"Solicitud {id} actualizada en {dto.NuevoEstado}" });
        }
    }
});

app.Run();

public record CrearSolicitudDto(
    string Descripcion,
    string Prioridad,
    string RiesgoSeguridad,
    string Categoria,
    string TipoServicio,
    string? Estado,
    int? IdUsuarioReporta,
    int? IdAreaEquipo
);

public record ActualizarEstadoDto(string NuevoEstado);