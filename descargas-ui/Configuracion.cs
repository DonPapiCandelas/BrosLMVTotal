// BrosLMV - Botones personalizados para CONTPAQi Comercial PRO
// Copyright (C) 2026 Cristofer Candelas Garcia
//
// This program is free software: you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation, either version 3 of the License, or
// (at your option) any later version.
//
// This program is distributed in the hope that it will be useful,
// but WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
// GNU General Public License for more details.
//
// You should have received a copy of the GNU General Public License
// along with this program.  If not, see <https://www.gnu.org/licenses/>.

// Configuracion.cs -- config.json vive junto al exe, gitignored. Solo trae la cadena de
// conexion a la BD propia (cifrada con DPAPI de maquina, igual que servicio.json; si el archivo
// viene en el formato viejo, en claro, se usa y se reescribe cifrado) -- las empresas (FIEL, contrasena cifrada) viven EN esa BD
// (tabla Empresa), no aqui, para poder tener varias sin editar un archivo por cada una.

using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using BrosLMV.Descargas.Datos;

namespace BrosLMV.DescargasUI
{
    internal sealed class Configuracion
    {
        [JsonIgnore]
        public string CadenaConexion { get; set; }

        public string CadenaConexionProtegida
        {
            get => string.IsNullOrWhiteSpace(CadenaConexion) ? null : ProteccionConfig.Proteger(CadenaConexion);
            set { if (!string.IsNullOrWhiteSpace(value)) CadenaConexion = ProteccionConfig.Desproteger(value); }
        }

        // Formato viejo (en claro): solo lectura, para migrar.
        [JsonPropertyName("CadenaConexion")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string CadenaConexionHeredada
        {
            get => null;
            set { if (!string.IsNullOrWhiteSpace(value) && string.IsNullOrWhiteSpace(CadenaConexion)) { CadenaConexion = value; _enClaro = true; } }
        }
        private bool _enClaro;

        private static string RutaArchivo => Path.Combine(AppContext.BaseDirectory, "config.json");

        public static Configuracion Cargar()
        {
            if (!File.Exists(RutaArchivo)) return null;
            var c = JsonSerializer.Deserialize<Configuracion>(File.ReadAllText(RutaArchivo));
            if (c != null && c._enClaro)
            {
                try { c.Guardar(); } catch { /* sin permiso para escribir: se usa igual y se migra la proxima vez */ }
            }
            return c;
        }

        public void Guardar()
        {
            var opciones = new JsonSerializerOptions { WriteIndented = true };
            File.WriteAllText(RutaArchivo, JsonSerializer.Serialize(this, opciones));
        }
    }
}
