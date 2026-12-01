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

// PaginaInicio.xaml.cs -- pantalla de inicio de la empresa activa. Lo primero que dice: si falta algún XML que el SAT sí reporta (la franja
// de completitud). Luego tres cifras, lo último que llegó y el estado de la descarga automática. Todo sale del ResumenEmpresa que calcula
// la Sesion; aquí solo se pinta.

using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using BrosLMV.Descargas.Datos;

namespace BrosLMV.DescargasUI.Paginas
{
    public partial class PaginaInicio : UserControl
    {
        private readonly Sesion _s;
        private readonly Action<string> _ir;
        private static readonly CultureInfo Es = new CultureInfo("es-MX");

        public PaginaInicio(Sesion sesion, Action<string> navegar)
        {
            InitializeComponent();
            _s = sesion; _ir = navegar;
            Loaded += (s, e) => { _s.ResumenActualizado += Pintar; Pintar(); };
            Unloaded += (s, e) => _s.ResumenActualizado -= Pintar;
        }

        private Window Ventana => Window.GetWindow(this);
        private Brush P(string clave) => (Brush)FindResource(clave);

        private static string Hace(TimeSpan t) =>
            t.TotalMinutes < 1 ? "un momento" : t.TotalMinutes < 60 ? (int)t.TotalMinutes + " min" : t.TotalHours < 48 ? (int)t.TotalHours + " h" : (int)t.TotalDays + " días";

        private void Pintar()
        {
            var r = _s.Resumen;
            if (_s.Empresa == null) return;
            if (r == null) { TxtFranjaTitulo.Text = "Calculando…"; TxtFranjaDetalle.Text = ""; BtnVerPorMes.Visibility = Visibility.Collapsed; return; }
            PintarFranja(r);
            PintarAvisoSalud(r);
            PintarCifras(r);
            PintarUltimos(r);
            PintarServicio(r);
        }

        // ---- Franja de completitud ----

        private void PintarFranja(ResumenEmpresa r)
        {
            var c = r.Completitud;
            BtnVerPorMes.Visibility = Visibility.Collapsed;
            if (c == null || !c.HayReporte)
            {
                Franja.Style = (Style)FindResource("BandaNeutra");
                TxtFranjaTitulo.Text = "Aún no hay reporte del SAT para comparar";
                TxtFranjaDetalle.Text = "Se pide solo; en cuanto llegue, aquí verás si falta algún XML.";
                return;
            }
            string revision = r.UltimaPasadaUtc.HasValue ? " Última revisión hace " + Hace(DateTime.UtcNow - r.UltimaPasadaUtc.Value) + "." : "";
            if (c.Faltan == 0)
            {
                Franja.Style = (Style)FindResource("BandaOk");
                TxtFranjaTitulo.Text = "No falta ningún XML";
                TxtFranjaDetalle.Text = "El SAT reporta " + c.VigentesSat.ToString("N0", Es) + " comprobantes vigentes y los " + c.VigentesSat.ToString("N0", Es) + " están descargados." + revision;
                return;
            }
            Franja.Style = (Style)FindResource(c.Faltan > 20 ? "BandaCritica" : "BandaAviso");
            TxtFranjaTitulo.Text = "Faltan " + c.Faltan.ToString("N0", Es) + " XML que el SAT sí reporta";
            string meses = string.Join(", ", c.Meses.Take(4).Select(m => Es.DateTimeFormat.GetMonthName(m.Mes) + " " + m.Anio + " (" + m.Faltan + ")")) + (c.Meses.Count > 4 ? " y " + (c.Meses.Count - 4) + " más" : "");
            string pedido = c.UltimaPeticionFaltantes.HasValue ? " Ya se pidieron de nuevo (hace " + Hace(DateTime.UtcNow - c.UltimaPeticionFaltantes.Value) + ")." : " Se vuelven a pedir solos.";
            TxtFranjaDetalle.Text = meses + "." + pedido + revision;
            BtnVerPorMes.Visibility = Visibility.Visible;
        }

        // Los avisos de Salud (menos el servicio y la completitud, que ya tienen su lugar) salen como UNA línea con texto humano: rojo solo si el
        // usuario tiene que hacer algo (e.firma, servicio detenido, XML perdidos); ámbar si se resuelve solo.
        private void PintarAvisoSalud(ResumenEmpresa r)
        {
            var lista = r.Salud.Where(h => h.Nivel != NivelSalud.Ok && h.Tema != "Servicio" && h.Tema != "Verificacion contra el SAT")
                .Select(h => (h, t: TraductorSalud.Traducir(h))).OrderByDescending(x => x.t.RequiereAccion).ThenByDescending(x => x.h.Nivel).ToList();
            if (lista.Count == 0) { AvisoSalud.Visibility = Visibility.Collapsed; return; }
            var primero = lista[0];
            AvisoSalud.Style = (Style)FindResource(primero.t.RequiereAccion ? "BandaCritica" : "BandaAviso");
            TxtAvisoSalud.Text = primero.t.Texto + (lista.Count > 1 ? "  Y " + (lista.Count - 1) + (lista.Count == 2 ? " aviso más." : " avisos más.") : "");
            TxtAvisoSalud.ToolTip = primero.t.Texto;
            AvisoSalud.Visibility = Visibility.Visible;
        }

        // ---- Cifras ----

        private void PintarCifras(ResumenEmpresa r)
        {
            K1Valor.Text = (r.NuevosHoyRecibidos + r.NuevosHoyEmitidos).ToString("N0", Es);
            K1Detalle.Text = r.NuevosHoyRecibidos.ToString("N0", Es) + " recibidos · " + r.NuevosHoyEmitidos.ToString("N0", Es) + " emitidos";

            K2Valor.Text = r.CanceladosMes.ToString("N0", Es);
            var com = r.Sistemas.FirstOrDefault(x => x.Clave == SistemaCfdi.Comercial);
            K2Detalle.Text = com != null && com.CanceladosPorRevisar > 0
                ? com.CanceladosPorRevisar.ToString("N0", Es) + (com.CanceladosPorRevisar == 1 ? " tiene documento en Comercial por revisar" : " tienen documento en Comercial por revisar")
                : r.CanceladosMes == 0 ? "Ninguno" : "";

            if (r.Sistemas.Count == 0)
            {
                K3Valor.Text = "—"; K3Detalle.Text = "Esta empresa no usa sistemas de CONTPAQi"; BtnRechazados.Visibility = Visibility.Collapsed;
                return;
            }
            K3Valor.Text = r.PorCargar.ToString("N0", Es);
            K3Valor.Foreground = P(r.PorCargar > 0 ? "PincelAviso" : "PincelOk");
            var pend = r.Sistemas.Where(x => x.Ok && x.Falta > 0).Select(x => x.Nombre + " " + x.Falta.ToString("N0", Es)).ToList();
            K3Detalle.Text = pend.Count > 0 ? string.Join(" · ", pend) : r.Sistemas.Any(x => x.Ok) ? "Todo está cargado" : "Aún sin comprobar";
            if (r.RechazadosAdd > 0)
            {
                BtnRechazados.Content = r.RechazadosAdd.ToString("N0", Es) + " rechazados por el ADD · ver por qué";
                BtnRechazados.Visibility = Visibility.Visible;
            }
            else BtnRechazados.Visibility = Visibility.Collapsed;
        }

        private void PintarUltimos(ResumenEmpresa r)
        {
            GridUltimos.ItemsSource = r.Ultimos.Take(8).ToList();
            TxtSinUltimos.Visibility = r.Ultimos.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            GridUltimos.Visibility = r.Ultimos.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        }

        // ---- Pie ----

        private void PintarServicio(ResumenEmpresa r)
        {
            var servicio = r.Salud.FirstOrDefault(h => h.Tema == "Servicio");
            if (servicio == null)
            {
                PuntoServicio.Fill = P("PincelTexto3"); TxtServicio.Text = "Sin datos de la descarga automática";
                TxtServicio.Foreground = P("PincelTexto2"); BtnVerQuePasa.Visibility = Visibility.Collapsed;
                return;
            }
            if (servicio.Nivel == NivelSalud.Ok)
            {
                PuntoServicio.Fill = P("PincelOk");
                string siguiente = "";
                if (r.UltimaPasadaUtc.HasValue)
                {
                    int faltan = Math.Max(1, 10 - (int)(DateTime.UtcNow - r.UltimaPasadaUtc.Value).TotalMinutes);
                    siguiente = " · siguiente revisión en " + faltan + " min";
                }
                TxtServicio.Text = "Descarga automática encendida" + siguiente;
                TxtServicio.Foreground = P("PincelTexto2"); BtnVerQuePasa.Visibility = Visibility.Collapsed;
            }
            else
            {
                bool critico = servicio.Nivel == NivelSalud.Critico;
                PuntoServicio.Fill = P(critico ? "PincelCritico" : "PincelAviso");
                TxtServicio.Text = critico ? "La descarga automática está detenida" : "La descarga automática no ha dado señales recientes";
                TxtServicio.Foreground = P(critico ? "PincelCritico" : "PincelAviso");
                TxtServicio.ToolTip = servicio.Detalle;
                BtnVerQuePasa.Visibility = Visibility.Visible;
            }
        }

        // ---- Acciones ----

        private async void BtnCargar_Click(object sender, RoutedEventArgs e) =>
            await Acciones.ElegirYCargarArchivosAsync(_s, Ventana, () => _s.CalcularResumen());
        private async void BtnNuevaDescarga_Click(object sender, RoutedEventArgs e) =>
            await Acciones.NuevaDescargaAsync(_s, Ventana, () => _s.CalcularResumen());
        private void BtnVerPorMes_Click(object sender, RoutedEventArgs e) => _ir("descargas");
        private void BtnVerSalud_Click(object sender, RoutedEventArgs e) => _ir("ajustes:salud");
        private void BtnRechazados_Click(object sender, RoutedEventArgs e) => _ir("cargar:rechazados");

        private void GridUltimos_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            if (GridUltimos.SelectedItem is CfdiReciente f)
                new CfdiDetalleWindow(_s.Conn, f.CfdiID) { Owner = Ventana }.ShowDialog();
        }
    }
}
