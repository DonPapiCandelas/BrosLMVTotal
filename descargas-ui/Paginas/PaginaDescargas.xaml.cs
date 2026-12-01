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

// PaginaDescargas.xaml.cs -- «Descargas del SAT»: un año con sus 12 meses (verde = completo contra el reporte del SAT, ámbar = faltan XML,
// gris = sin datos o futuro), el detalle del mes elegido (lo que antes eran Cobertura y Conciliación), lo que se hace para recuperar lo que
// falta y el historial de solicitudes plegado. Pedir al SAT y cargar archivos se hacen con Acciones (un solo camino, el mismo de Inicio).

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using BrosLMV.Descargas.Cola;
using BrosLMV.Descargas.Datos;

namespace BrosLMV.DescargasUI.Paginas
{
    public partial class PaginaDescargas : UserControl
    {
        private readonly Sesion _s;
        private static readonly CultureInfo Es = new CultureInfo("es-MX");
        private List<SolicitudRow> _solicitudes = new List<SolicitudRow>();
        private List<ConciliacionFila> _conciliacion = new List<ConciliacionFila>();
        private readonly Dictionary<string, List<(DateTime Desde, DateTime Hasta)>> _huecos = new Dictionary<string, List<(DateTime, DateTime)>>();
        private Dictionary<(int, int), int> _faltantesPorMes = new Dictionary<(int, int), int>();
        private int _anio = DateTime.Today.Year;
        private int _anioMin = DateTime.Today.Year;
        private int _mesElegido;   // 0 = ninguno

        public PaginaDescargas(Sesion sesion)
        {
            InitializeComponent();
            _s = sesion;
            Loaded += (s, e) => Recargar();
        }

        private Window Ventana => Window.GetWindow(this);
        private Brush P(string clave) => (Brush)FindResource(clave);

        // Un solo refresco al entrar y después de cada acción.
        private void Recargar()
        {
            Cursor = System.Windows.Input.Cursors.Wait;
            try
            {
                var emp = _s.DatosEmpresa();
                if (emp == null) return;
                _conciliacion = Conciliacion.Calcular(_s.Conn, emp.RFC);
                _faltantesPorMes = Conciliacion.FaltantesPorMes(_conciliacion).ToDictionary(x => (x.Anio, x.Mes), x => x.Faltan);
                int hoy = DateTime.Today.Year;
                _anioMin = Math.Min(hoy, Math.Min(emp.AnioInicioDescargas ?? hoy, _conciliacion.Count > 0 ? _conciliacion.Min(f => f.Anio) : hoy));
                if (_anio < _anioMin) _anio = _anioMin;
                CalcularHuecos(emp);
                PintarMeses();
                PintarFaltantes(emp);
                CargarSolicitudes(emp);
                if (_mesElegido > 0) PintarDetalleMes();
            }
            finally { Cursor = System.Windows.Input.Cursors.Arrow; }
        }

        private void CalcularHuecos(EmpresaFila emp)
        {
            _huecos.Clear();
            var hoy = DateTime.Today;
            var hasta = DateTime.Now.Hour >= 15 ? hoy : hoy.AddDays(-1);   // como en Salud: hasta las 15:00 el día en curso no se exige
            foreach (var tipo in new[] { "Recibidos", "Emitidos" })
                _huecos[tipo] = Huecos.Todos(BrosSatDb.ObtenerRangosCubiertos(_s.Conn, emp.RFC, "CFDI", tipo), new DateTime(_anioMin, 1, 1), hasta);
        }

        // ---- Los 12 meses ----

        private void PintarMeses()
        {
            LblAnio.Text = _anio.ToString();
            BtnAnioSiguiente.IsEnabled = _anio < DateTime.Today.Year;
            FilaMeses.Children.Clear();
            for (int m = 1; m <= 12; m++)
            {
                int mes = m;
                var filas = _conciliacion.Where(f => f.Anio == _anio && f.Mes == mes).ToList();
                int faltan = _faltantesPorMes.TryGetValue((_anio, mes), out var fm) ? fm : 0;
                bool futuro = new DateTime(_anio, mes, 1) > DateTime.Today;
                bool hayReporte = filas.Any(f => f.HayMetadata);
                int descargados = filas.Sum(f => f.Descargados);

                string fondo, borde, texto, estado; string numero = null; string glifo = null;
                if (futuro) { fondo = "PincelSuperficie2"; borde = "PincelBorde"; texto = "PincelTextoDeshabilitado"; estado = "Aún no transcurre"; }
                else if (!hayReporte) { fondo = "PincelSuperficie2"; borde = "PincelBorde"; texto = "PincelTexto3"; estado = descargados > 0 ? "Sin reporte del SAT para comparar · " + descargados.ToString("N0", Es) + " XML descargados" : "Sin datos"; }
                else if (faltan > 0) { fondo = "PincelAvisoFondo"; borde = "PincelAvisoBorde"; texto = "PincelAviso"; numero = faltan.ToString("N0", Es); estado = "Faltan " + faltan.ToString("N0", Es) + " XML"; }
                else { fondo = "PincelOkFondo"; borde = "PincelOkBorde"; texto = "PincelOk"; glifo = ""; estado = "Completo"; }

                var contenido = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                string abreviado = Es.DateTimeFormat.GetAbbreviatedMonthName(mes).Replace(".", "");
                contenido.Children.Add(new TextBlock { Text = char.ToUpper(abreviado[0]) + abreviado.Substring(1), FontWeight = FontWeights.SemiBold, Foreground = P(texto), HorizontalAlignment = HorizontalAlignment.Center });
                if (numero != null) contenido.Children.Add(new TextBlock { Text = numero, FontSize = 16, FontWeight = FontWeights.SemiBold, Foreground = P(texto), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 4, 0, 0) });
                else if (glifo != null) contenido.Children.Add(new TextBlock { Text = glifo, FontFamily = (FontFamily)FindResource("FuenteIconos"), FontSize = 14, Foreground = P(texto), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 6, 0, 0) });

                bool elegido = _mesElegido == mes;
                var celda = new Border
                {
                    Child = contenido, Height = 66, Margin = new Thickness(3), CornerRadius = (CornerRadius)FindResource("RadioControl"), Cursor = System.Windows.Input.Cursors.Hand,
                    Background = P(fondo), BorderBrush = P(elegido ? "PincelAcento" : borde), BorderThickness = new Thickness(elegido ? 2 : 1),
                    ToolTip = char.ToUpper(Es.DateTimeFormat.GetMonthName(mes)[0]) + Es.DateTimeFormat.GetMonthName(mes).Substring(1) + " " + _anio + " · " + estado
                };
                celda.MouseLeftButtonUp += (s, e) => { _mesElegido = mes; GridFaltantes.Visibility = Visibility.Collapsed; PintarMeses(); PintarDetalleMes(); };
                FilaMeses.Children.Add(celda);
            }
        }

        private void BtnAnioAnterior_Click(object sender, RoutedEventArgs e) { if (_anio > _anioMin) { _anio--; _mesElegido = 0; DetalleMes.Visibility = Visibility.Collapsed; PintarMeses(); } }
        private void BtnAnioSiguiente_Click(object sender, RoutedEventArgs e) { if (_anio < DateTime.Today.Year) { _anio++; _mesElegido = 0; DetalleMes.Visibility = Visibility.Collapsed; PintarMeses(); } }

        private void BtnCsv_Click(object sender, RoutedEventArgs e)
        {
            if (_conciliacion.Count == 0) { Acciones.Aviso(Ventana, "Todavía no hay nada que exportar."); return; }
            var dlg = new Microsoft.Win32.SaveFileDialog { Filter = "CSV (*.csv)|*.csv", FileName = "conciliacion_" + _s.Empresa.RFC + "_" + DateTime.Today.ToString("yyyyMMdd") + ".csv" };
            if (dlg.ShowDialog(Ventana) != true) return;
            System.IO.File.WriteAllText(dlg.FileName, Conciliacion.ACsv(_conciliacion), new System.Text.UTF8Encoding(true));
            Acciones.Aviso(Ventana, "Archivo guardado:\n" + dlg.FileName);
        }

        // ---- Detalle del mes ----

        private (int cubiertos, int total) DiasCubiertos(string tipo, int anio, int mes)
        {
            var ini = new DateTime(anio, mes, 1);
            var fin = ini.AddMonths(1).AddDays(-1);
            var hoy = DateTime.Today;
            var hasta = DateTime.Now.Hour >= 15 ? hoy : hoy.AddDays(-1);
            if (ini > hasta) return (0, 0);
            var tope = fin < hasta ? fin : hasta;
            int total = (int)(tope - ini).TotalDays + 1, sin = 0;
            if (_huecos.TryGetValue(tipo, out var huecos))
                foreach (var h in huecos)
                {
                    var a = h.Desde.Date > ini ? h.Desde.Date : ini;
                    var b = h.Hasta.Date < tope ? h.Hasta.Date : tope;
                    if (a <= b) sin += (int)(b - a).TotalDays + 1;
                }
            return (Math.Max(0, total - sin), total);
        }

        private void PintarDetalleMes()
        {
            if (_mesElegido == 0) { DetalleMes.Visibility = Visibility.Collapsed; return; }
            DetalleMes.Visibility = Visibility.Visible;
            string nombre = Es.DateTimeFormat.GetMonthName(_mesElegido);
            LblMesTitulo.Text = char.ToUpper(nombre[0]) + nombre.Substring(1) + " " + _anio;
            var filas = _conciliacion.Where(f => f.Anio == _anio && f.Mes == _mesElegido).OrderBy(f => f.Tipo).ToList();
            GridConciliacion.ItemsSource = filas;
            GridConciliacion.Visibility = filas.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
            var partes = new List<string>();
            foreach (var tipo in new[] { "Recibidos", "Emitidos" })
            {
                var (cub, tot) = DiasCubiertos(tipo, _anio, _mesElegido);
                if (tot > 0) partes.Add(tipo + ": " + cub + " de " + tot + " días cubiertos por solicitudes");
            }
            LblMesDetalle.Text = filas.Count == 0 && partes.Count == 0 ? "Todavía no hay datos de este mes." : string.Join("  ·  ", partes);
            BtnVerCuales.Visibility = filas.Sum(f => f.Faltan) > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private void BtnVerCuales_Click(object sender, RoutedEventArgs e)
        {
            if (GridFaltantes.Visibility == Visibility.Visible) { GridFaltantes.Visibility = Visibility.Collapsed; BtnVerCuales.Content = "Ver cuáles faltan"; return; }
            GridFaltantes.ItemsSource = ConsultasUi.ObtenerFaltantes(_s.Conn, _s.Empresa.RFC, _anio, _mesElegido);
            GridFaltantes.Visibility = Visibility.Visible;
            BtnVerCuales.Content = "Ocultar la lista";
        }

        private void BtnCerrarMes_Click(object sender, RoutedEventArgs e) { _mesElegido = 0; DetalleMes.Visibility = Visibility.Collapsed; PintarMeses(); }

        // ---- Lo que se hace para conseguir los faltantes ----

        private void PintarFaltantes(EmpresaFila emp)
        {
            var c = Completitud.Calcular(_s.Conn, emp.RFC);
            if (!c.HayReporte)
            {
                FranjaFaltantes.Style = (Style)FindResource("BandaNeutra");
                LblFaltantes.Text = "Aún no hay reporte del SAT. Se pide solo y, en cuanto llegue, se compara contra tus XML.";
                return;
            }
            if (c.Faltan == 0)
            {
                FranjaFaltantes.Style = (Style)FindResource("BandaOk");
                LblFaltantes.Text = "No hay XML por recuperar: lo que el SAT reporta como vigente ya está descargado.";
                return;
            }
            FranjaFaltantes.Style = (Style)FindResource("BandaAviso");
            int enCurso = ConsultasUi.SolicitudesDeFaltantesEnCurso(_s.Conn, emp.RFC);
            string meses = string.Join(", ", c.Meses.Take(4).Select(m => Es.DateTimeFormat.GetMonthName(m.Mes) + " " + m.Anio + " (" + m.Faltan + ")")) + (c.Meses.Count > 4 ? " y " + (c.Meses.Count - 4) + " más" : "");
            string ultima = c.UltimaPeticionFaltantes.HasValue ? " Última petición hace " + Hace(DateTime.UtcNow - c.UltimaPeticionFaltantes.Value) + "." : " Se piden solos en la siguiente revisión.";
            LblFaltantes.Text = "Recuperando " + c.Faltan.ToString("N0", Es) + " XML que faltan: " + meses + "." + (enCurso > 0 ? " El SAT está preparando " + enCurso + (enCurso == 1 ? " solicitud." : " solicitudes.") : "") + ultima;
        }

        private static string Hace(TimeSpan t) =>
            t.TotalMinutes < 1 ? "un momento" : t.TotalMinutes < 60 ? (int)t.TotalMinutes + " min" : t.TotalHours < 48 ? (int)t.TotalHours + " h" : (int)t.TotalDays + " días";

        // ---- Solicitudes ----

        private void CargarSolicitudes(EmpresaFila emp)
        {
            _solicitudes = BrosSatDb.ObtenerSolicitudesRecientes(_s.Conn, emp.RFC).Select(x => new SolicitudRow
            {
                IdSolicitud = x.IdSolicitud, Tipo = x.Tipo, TipoSolicitud = x.TipoSolicitud,
                Rango = x.FechaInicial.ToString("dd/MM/yyyy") + " – " + x.FechaFinal.ToString("dd/MM/yyyy"),
                EstatusSat = x.Estatus, ErrorDescarga = x.UltimoErrorPaquete, NumeroCFDIs = x.NumeroCFDIs?.ToString() ?? "-",
                Fecha = x.FechaSolicitud.ToLocalTime().ToString("dd/MM/yyyy HH:mm"), FechaSolicitudUtc = x.FechaSolicitud
            }).ToList();

            int pendientes = _solicitudes.Count(s => s.EstatusCategoria == "Pendiente");
            int terminadasHoy = ConsultasUi.TerminadasHoy(_s.Conn, emp.RFC);
            int errores = _solicitudes.Count(s => s.EstatusCategoria == "Rechazada");
            LblSolicitudes.Text = "Solicitudes en curso: " + pendientes + " · terminadas hoy: " + terminadasHoy + (errores > 0 ? " · con error: " + errores : "") + " ·";
            AplicarFiltro();
        }

        private void BtnHistorial_Click(object sender, RoutedEventArgs e)
        {
            bool abrir = PanelHistorial.Visibility != Visibility.Visible;
            PanelHistorial.Visibility = abrir ? Visibility.Visible : Visibility.Collapsed;
            BtnHistorial.Content = abrir ? "ocultar historial" : "ver historial";
        }

        // La vista abre en "En proceso": no se mezclan tareas activas con un archivo histórico. Las filas "Reemplazada" se ocultan desde SQL.
        private void AplicarFiltro()
        {
            string categoria = TabSolicitudesPendientes.IsChecked == true ? "Pendiente" : TabSolicitudesTerminadas.IsChecked == true ? "Terminada" : "Rechazada";
            var filas = _solicitudes.Where(s => s.EstatusCategoria == categoria).ToList();
            GridSolicitudes.ItemsSource = filas;
            VacioSolicitudes.Visibility = filas.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            GridSolicitudes.Visibility = filas.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
            VacioSolicitudes.Text = categoria == "Pendiente" ? "No hay solicitudes en espera." : categoria == "Terminada" ? "Aquí aparecerán las solicitudes que el SAT ya entregó." : "Ninguna solicitud fue rechazada ni terminó con error.";
        }

        private void FiltroSolicitud_Changed(object sender, RoutedEventArgs e) { if (IsLoaded) AplicarFiltro(); }

        private void BtnLimpiarSolicitudes_Click(object sender, RoutedEventArgs e)
        {
            var r = MessageBox.Show(Ventana,
                "Se ocultarán de esta vista las solicitudes terminadas o con error de más de 30 días, y todas las marcadas como reemplazadas.\n\n" +
                "No se borra ningún XML ni dato de auditoría. Las solicitudes que siguen trabajando nunca se ocultan.",
                "Limpiar historial", MessageBoxButton.OKCancel, MessageBoxImage.Question);
            if (r != MessageBoxResult.OK) return;
            int ocultadas = BrosSatDb.OcultarSolicitudesHistoricas(_s.Conn, _s.Empresa.RFC);
            Recargar();
            Acciones.Aviso(Ventana, ocultadas == 0 ? "No había solicitudes antiguas para ocultar." : ocultadas + " solicitudes antiguas ya no aparecen en la vista.", "Historial limpio");
        }

        // ---- Acciones (el mismo camino que en Inicio) ----

        private async void BtnRevisar_Click(object sender, RoutedEventArgs e) => await Acciones.RevisarPendientesAsync(_s, Ventana, () => { Recargar(); _s.CalcularResumen(); });
        private async void BtnNuevaDescarga_Click(object sender, RoutedEventArgs e) => await Acciones.NuevaDescargaAsync(_s, Ventana, () => { Recargar(); _s.CalcularResumen(); });
        private async void BtnCargarXml_Click(object sender, RoutedEventArgs e) => await Acciones.ElegirYCargarArchivosAsync(_s, Ventana, () => { Recargar(); _s.CalcularResumen(); });

        private void Pagina_DragOver(object sender, DragEventArgs e)
        {
            bool archivos = e.Data.GetDataPresent(DataFormats.FileDrop) && !Acciones.Ocupado;
            e.Effects = archivos ? DragDropEffects.Copy : DragDropEffects.None;
            ZonaSoltar.Visibility = archivos ? Visibility.Visible : Visibility.Collapsed;
            e.Handled = true;
        }

        private void Pagina_DragLeave(object sender, DragEventArgs e) => ZonaSoltar.Visibility = Visibility.Collapsed;

        private async void Pagina_Drop(object sender, DragEventArgs e)
        {
            ZonaSoltar.Visibility = Visibility.Collapsed;
            if (Acciones.Ocupado || !e.Data.GetDataPresent(DataFormats.FileDrop)) return;
            await Acciones.CargarArchivosAsync(_s, Ventana, (string[])e.Data.GetData(DataFormats.FileDrop), () => { Recargar(); _s.CalcularResumen(); });
        }
    }
}
