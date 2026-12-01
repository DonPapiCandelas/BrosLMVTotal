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

// Acciones.cs -- acciones contra el SAT y de carga manual que se disparan desde más de una pantalla (Inicio y Descargas del SAT).
// Un solo camino para cada una: la lógica vive aquí y las páginas solo la llaman. La FIEL se descifra (DPAPI) solo en memoria, al usarla.

using System;
using System.Linq;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Threading.Tasks;
using System.Windows;
using BrosLMV.Descargas.Cola;
using BrosLMV.Descargas.Datos;
using BrosLMV.Descargas.Sat;

namespace BrosLMV.DescargasUI
{
    internal static class Acciones
    {
        // Una sola acción larga a la vez en toda la ventana (cargar, pedir al SAT, revisar pendientes).
        public static bool Ocupado { get; private set; }

        public static void Aviso(Window dueno, string texto, string titulo = "BrosLMV Descargas", MessageBoxImage icono = MessageBoxImage.Information) =>
            MessageBox.Show(dueno, texto, titulo, MessageBoxButton.OK, icono);

        private static (X509Certificate2 cert, RSA llave) CargarFiel(EmpresaRow empresa)
        {
            string password = DpapiHelper.Descifrar(empresa.PasswordCifrada);
            var cert = SatFirmaXml.CargarFiel(empresa.RutaCer, empresa.RutaKey, password, out var llave);
            return (cert, llave);
        }

        // candado: recurso de CandadoDescargas que se toma mientras dura la acción. Si el servicio (u otro proceso) ya lo tiene, NO se corre
        // en paralelo (dos procesos podían bajar el mismo paquete y gastar sus 2 descargas): se avisa al usuario.
        private static async Task EjecutarConBloqueo(Sesion s, Window dueno, Func<Task> accion, string mensajeExito, Action alTerminar, string candado = null)
        {
            if (Ocupado) return;
            Ocupado = true; dueno.Cursor = System.Windows.Input.Cursors.Wait;
            bool candadoTomado = false;
            try
            {
                if (candado != null)
                {
                    candadoTomado = CandadoDescargas.Tomar(s.Conn, candado);
                    if (!candadoTomado) { Aviso(dueno, CandadoDescargas.MensajeOcupado); return; }
                }
                await accion();
                alTerminar?.Invoke();
                Aviso(dueno, mensajeExito);
            }
            catch (Exception ex) { Aviso(dueno, "Error: " + ex.Message, "BrosLMV Descargas", MessageBoxImage.Error); }
            finally
            {
                if (candadoTomado) CandadoDescargas.Liberar(s.Conn, candado);
                Ocupado = false; dueno.Cursor = System.Windows.Input.Cursors.Arrow;
            }
        }

        // ---- Pedir al SAT ----

        public static async Task RevisarPendientesAsync(Sesion s, Window dueno, Action alTerminar)
        {
            var emp = s.Empresa;
            await EjecutarConBloqueo(s, dueno, async () =>
            {
                var (cert, llave) = CargarFiel(emp);
                using (llave)
                    await SolicitudWorker.EjecutarPasadaAsync(s.Conn, cert, llave, emp.CarpetaXml, emp.EstructuraCarpetas, emp.PlantillaNombreArchivo, emp.RFC,
                        emp.ComercialCarpetaXmlRecibidos, emp.ComercialCarpetaXmlEmitidos, emp.ComercialConexionSql);
                await ContabilidadAdd.CargarAutomaticoAsync(s.Conn, emp.RFC, emp.Nombre);
                await ComercialPremium.CargarAutomaticoAsync(s.Conn, emp.RFC, emp.Nombre);
            }, "Revisión terminada.", alTerminar, CandadoDescargas.Descarga);
        }

        // Abre directo la ventana de nueva descarga y, si se confirma, manda las solicitudes.
        public static async Task NuevaDescargaAsync(Sesion s, Window dueno, Action alTerminar)
        {
            if (Ocupado) return;
            var dlg = new SolicitarWindow { Owner = dueno };
            if (dlg.ShowDialog() != true) return;
            var emp = s.Empresa;

            await EjecutarConBloqueo(s, dueno, async () =>
            {
                var (cert, llave) = CargarFiel(emp);
                using (llave)
                {
                    var auth = await SatSoapClient.AutenticarAsync(cert, llave);
                    if (!auth.Exito) throw new Exception("Autenticación: " + auth.Error);
                    string tipo = dlg.EsRecibidos ? "Recibidos" : "Emitidos";

                    // Un rango grande en UNA sola SolicitaDescarga arriesga un paquete demasiado grande (visto en vivo: 7+ meses -> 1332 CFDI, agotó sus
                    // 2 descargas con contenido vacío, CodEstatus=5008, bug #16 en DOCUMENTACION.md). SolicitarWindow ya lo parte en tramos de mes de
                    // calendario: una SolicitaDescarga real por tramo y, dentro de cada tramo, CFDI + Metadata juntos (pedido del usuario 2026-08-14):
                    // Metadata da el número exacto de lo que existe en el SAT (incluye cancelados) y sirve de respaldo con datos básicos.
                    // Igual que el ciclo automático: SolicitarConDesfaseAsync respeta el freno anti-rechazos y, ante 5002 / "agotadas de por
                    // vida" (el SAT ya recibió esos mismos parámetros), reintenta con un rango ensanchado por segundos; registra la solicitud
                    // con las fechas realmente enviadas. Un timeout o fallo de red NO cuenta como rechazo.
                    var empresaFila = s.DatosEmpresa() ?? Sesion.AFila(emp);
                    var tok = TokenSat.Para(cert, llave, auth.Token);
                    string rfcEmisor = dlg.EsRecibidos ? null : emp.RFC, rfcReceptor = dlg.EsRecibidos ? emp.RFC : null;
                    foreach (var (desdeTramo, hastaTramo) in dlg.Chunks)
                    {
                        foreach (var tipoSolicitud in new[] { "CFDI", "Metadata" })
                        {
                            var res = await AutoSolicitador.SolicitarConDesfaseAsync(s.Conn, empresaFila, tipo, cert, llave, tok, rfcEmisor, rfcReceptor,
                                desdeTramo, hastaTramo, tipoSolicitud, "Manual");
                            if (res.Frenado)
                                throw new Exception("El SAT rechazó muchas solicitudes seguidas y están en pausa unas horas (" + tipoSolicitud + ", " + desdeTramo.ToString("yyyy-MM") + "). Se retoman solas; revisa Ajustes > Salud.");
                            if (!res.Sat.Exito)
                                throw new Exception("SolicitaDescarga (" + tipoSolicitud + ", " + desdeTramo.ToString("yyyy-MM") + "): " + res.Sat.Error);
                        }
                    }
                }
            }, "Solicitud(es) enviada(s) al SAT (CFDI y reporte del SAT por cada mes). Usa «Revisar ahora» en unos minutos para ver el estatus.", alTerminar, CandadoDescargas.Solicitud);
        }

        // ---- Carga manual de XML / ZIP (botón o arrastrar y soltar) ----

        // Abre directo el selector de archivos y carga lo que se elija.
        public static Task ElegirYCargarArchivosAsync(Sesion s, Window dueno, Action alTerminar)
        {
            var dlg = new Microsoft.Win32.OpenFileDialog { Multiselect = true, Filter = "CFDI (*.xml;*.zip)|*.xml;*.zip", Title = "Elige XML o ZIP de CFDI" };
            return dlg.ShowDialog(dueno) == true ? CargarArchivosAsync(s, dueno, dlg.FileNames, alTerminar) : Task.CompletedTask;
        }

        public static async Task CargarArchivosAsync(Sesion s, Window dueno, string[] rutas, Action alTerminar)
        {
            var datos = s.DatosEmpresa();
            if (datos == null || Ocupado) return;
            Ocupado = true; dueno.Cursor = System.Windows.Input.Cursors.Wait;
            try
            {
                var filas = await CargaManual.ImportarAsync(s.Conn, datos, rutas);
                int nuevos = filas.Count(f => f.Resultado == ResultadoCarga.Nuevo);
                int ya = filas.Count(f => f.Resultado == ResultadoCarga.YaExistia);
                var problemas = filas.Where(f => f.Resultado != ResultadoCarga.Nuevo && f.Resultado != ResultadoCarga.YaExistia).ToList();
                var sb = new System.Text.StringBuilder();
                sb.AppendLine("Revisados: " + filas.Count + " comprobante(s) de " + s.Empresa.Nombre + ".");
                sb.AppendLine("• Nuevos: " + nuevos);
                sb.AppendLine("• Ya estaban: " + ya);
                sb.AppendLine("• Con problema: " + problemas.Count);
                foreach (var p in problemas.Take(12)) sb.AppendLine("    – " + p.Archivo + ": " + p.Detalle);
                if (problemas.Count > 12) sb.AppendLine("    … y " + (problemas.Count - 12) + " más.");
                if (nuevos > 0) sb.AppendLine(Environment.NewLine + "Su estatus ante el SAT se confirma en la siguiente verificación automática.");
                Aviso(dueno, sb.ToString(), "Carga manual", problemas.Count > 0 ? MessageBoxImage.Warning : MessageBoxImage.Information);
                alTerminar?.Invoke();
            }
            catch (Exception ex) { Aviso(dueno, "No se pudo completar la carga:" + Environment.NewLine + Environment.NewLine + ex.Message, "Carga manual", MessageBoxImage.Warning); }
            finally { Ocupado = false; dueno.Cursor = System.Windows.Input.Cursors.Arrow; }
        }
    }
}
