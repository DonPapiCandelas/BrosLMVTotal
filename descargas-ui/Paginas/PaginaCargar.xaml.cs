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

// PaginaCargar.xaml.cs -- «Cargar a CONTPAQi»: una tarjeta por sistema que usa la empresa (Comercial, Contabilidad/ADD, Premium) con lo que ya
// está, lo que falta y por qué, y UNA acción principal por tarjeta. Debajo, el detalle: por mes (lo que era el Mapa de CFDI), vínculos con
// documentos y cancelaciones de Comercial, y los rechazados por el ADD. Todo se LEE de cada sistema (MapaCfdi) y cada carga usa el motor
// que ya existía; aquí solo se orquesta.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using BrosLMV.DescargasUI.Controles;
using BrosLMV.Descargas.Cola;
using BrosLMV.Descargas.Datos;
using ClosedXML.Excel;

namespace BrosLMV.DescargasUI.Paginas
{
    public partial class PaginaCargar : UserControl, INavegable
    {
        // Fila de la tabla por mes. PROPIEDADES: WPF no resuelve campos.
        public sealed class MapaVista
        {
            internal MapaFila Fila;
            public string MesTexto => Fila.MesTexto;
            public string Tipo => Fila.Tipo;
            public string Sat { get; set; }
            public string Descargados { get; set; }
            public string SoloAdd { get; set; }
            public Style EstiloSoloAdd { get; set; }
            public string Comercial { get; set; }
            public string Premium { get; set; }
            public string Add { get; set; }
            public string Poliza { get; set; }
            public string FaltaAdd { get; set; }
            public string FaltaComercial { get; set; }
            public string SinPoliza { get; set; }
            public Style EstiloFaltaAdd { get; set; }
            public Style EstiloFaltaComercial { get; set; }
            public Style EstiloSinPoliza { get; set; }
        }

        public sealed class RechazoVista
        {
            internal ResumenCarga.Rechazo R;
            public string FechaTexto => R.Fecha.HasValue ? R.Fecha.Value.ToString("dd/MM/yyyy") : "";
            public string Tipo => R.Tipo;
            public string Contraparte => R.Contraparte;
            public string TotalTexto => R.Total.HasValue ? R.Total.Value.ToString("N2") : "";
            public int Intentos => R.Intentos;
            public string UltimoTexto => R.UltimoIntento.ToLocalTime().ToString("dd/MM/yyyy HH:mm");
            public string UuidTexto => R.Uuid.ToString().ToUpperInvariant();
        }

        private readonly Sesion _s;
        private readonly Action<string> _ir;
        private Dictionary<string, ResultadoVerificacion> _verif = new Dictionary<string, ResultadoVerificacion>();
        private List<MapaFila> _filas = new List<MapaFila>();
        private List<SistemaCarga> _sistemas = new List<SistemaCarga>();
        private bool _cargando;
        private bool _ocupado;
        private PaginaVinculos _vinculos;
        private PaginaCancelaciones _cancelaciones;
        private const int LimiteDetalle = 3000;

        public PaginaCargar(Sesion sesion, Action<string> navegar)
        {
            InitializeComponent();
            _s = sesion; _ir = navegar;
            ChkNomina.IsChecked = !_s.Empresa.OcultarNominas;
            Loaded += async (s, e) => await IniciarAsync();
        }

        public void Abrir(string parametro)
        {
            if (parametro == "rechazados") TabRechazados.IsChecked = true;
            else if (parametro == "cancelaciones") TabCancel.IsChecked = true;
            else if (parametro == "sindocumento") TabSinDoc.IsChecked = true;
        }

        private Window Ventana => Window.GetWindow(this);
        private string Rfc => _s.Empresa.RFC;
        private bool IncluirNomina => ChkNomina.IsChecked == true;
        private Brush P(string clave) => (Brush)FindResource(clave);

        // Un sistema que la empresa no usa no cuenta aunque queden lecturas viejas.
        private bool Usa(string sistema) => sistema == SistemaCfdi.Comercial ? _s.Perfil.ComercialPro : sistema == SistemaCfdi.Premium ? _s.Perfil.ComercialPremium : (sistema == SistemaCfdi.Add || sistema == SistemaCfdi.Polizas) ? _s.Perfil.Contabilidad : true;
        private bool Ok(string sistema) => Usa(sistema) && _verif.TryGetValue(sistema, out var v) && v.Ok;

        private async Task IniciarAsync()
        {
            Cargar();
            // Primera vez: no hay nada leído todavía, se lee solo para no mostrar una pantalla vacía
            // (o cuando la empresa empieza a usar un sistema del que todavía no se ha leído nada).
            bool faltaLeer = new[] { SistemaCfdi.Disco, SistemaCfdi.Comercial, SistemaCfdi.Premium, SistemaCfdi.Add, SistemaCfdi.Polizas }.Any(x => Usa(x) && !_verif.ContainsKey(x));
            if (faltaLeer && _filas.Count > 0) await VerificarAsync();
        }

        // Lo de un sistema que la empresa no usa no se muestra (ni tarjeta, ni columnas, ni filtros).
        private void AplicarPerfil()
        {
            var perfil = _s.Perfil;
            var com = perfil.ComercialPro ? Visibility.Visible : Visibility.Collapsed; var con = perfil.Contabilidad ? Visibility.Visible : Visibility.Collapsed;
            var pre = perfil.ComercialPremium ? Visibility.Visible : Visibility.Collapsed;
            // columnas de la tabla por mes: 4 Solo en el ADD · 5 Comercial · 6 Premium · 7 ADD · 8 Con póliza · 9 Faltan en el ADD · 10 Faltan en Comercial · 11 Sin póliza
            // Visibles siempre: Mes, Tipo, SAT, Tus XML, Faltan en Comercial, Faltan en el ADD, Sin póliza. El resto, en «Más columnas».
            bool mas = TglMas.IsChecked == true;
            var masCon = con == Visibility.Visible && mas ? Visibility.Visible : Visibility.Collapsed;
            foreach (int i in new[] { 4, 7, 8 }) GridMapa.Columns[i].Visibility = masCon;
            foreach (int i in new[] { 9, 11 }) GridMapa.Columns[i].Visibility = con;
            GridMapa.Columns[10].Visibility = com;
            GridMapa.Columns[5].Visibility = com == Visibility.Visible && mas ? Visibility.Visible : Visibility.Collapsed;
            GridMapa.Columns[6].Visibility = pre == Visibility.Visible && mas ? Visibility.Visible : Visibility.Collapsed;
            // detalle: 8 Comercial · 9 Premium · 10 ADD · 11 Pólizas
            GridDetalle.Columns[8].Visibility = com; GridDetalle.Columns[9].Visibility = pre; GridDetalle.Columns[10].Visibility = con; GridDetalle.Columns[11].Visibility = con;
        }

        private void Cargar()
        {
            _cargando = true;
            try
            {
                AplicarPerfil();
                _verif = MapaCfdi.ObtenerVerificaciones(_s.Conn, Rfc);
                _sistemas = ResumenCarga.Calcular(_s.Conn, Rfc, _s.Perfil, IncluirNomina, out _filas);
                PintarTabla();
                PintarTarjetas();
                PintarAviso();
                LlenarFiltroDetalle();
                Vacio.Visibility = _filas.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
                TabSinDoc.Visibility = _s.Perfil.ComercialPro && !string.IsNullOrWhiteSpace(_s.Empresa.ComercialConexionSql) ? Visibility.Visible : Visibility.Collapsed;
                TabCancel.Visibility = _s.Perfil.ComercialPro ? Visibility.Visible : Visibility.Collapsed;
                TabRechazados.Visibility = _s.Perfil.Contabilidad ? Visibility.Visible : Visibility.Collapsed;
                var rech = _sistemas.FirstOrDefault(x => x.Clave == SistemaCfdi.Add)?.Rechazados ?? 0;
                TabRechazados.Content = rech > 0 ? "Rechazados por el ADD (" + rech.ToString("N0") + ")" : "Rechazados por el ADD";
                var canc = _sistemas.FirstOrDefault(x => x.Clave == SistemaCfdi.Comercial)?.CanceladosPorRevisar ?? 0;
                TabCancel.Content = canc > 0 ? "Cancelaciones (" + canc.ToString("N0") + ")" : "Cancelaciones";
            }
            catch (Exception ex) { LblVerificacion.Text = "No se pudo leer: " + ex.Message; }
            finally { _cargando = false; }
            CargarDetalle();
            if (TabRechazados.IsChecked == true) CargarRechazados();
        }

        // ---- Tarjetas por sistema ----

        private TextBlock Texto(string texto, string estilo, Brush color = null, Thickness? margen = null)
        {
            var t = new TextBlock { Text = texto, Style = (Style)FindResource(estilo) };
            if (color != null) t.Foreground = color;
            if (margen.HasValue) t.Margin = margen.Value;
            return t;
        }

        private Button Boton(string texto, bool principal, RoutedEventHandler clic, Thickness? margen = null)
        {
            var b = new Button { Content = texto, Style = (Style)FindResource(principal ? "Primary" : "Subtle"), HorizontalAlignment = HorizontalAlignment.Left, Margin = margen ?? new Thickness(0, 14, 0, 0) };
            if (!principal) { b.Padding = new Thickness(0, 2, 0, 2); b.MinHeight = 24; }
            b.Click += clic;
            return b;
        }

        private void PintarTarjetas()
        {
            Tarjetas.Children.Clear();
            bool soloCarpetas = _s.Perfil.ComercialPro && !_sistemas.Any(x => x.Clave == SistemaCfdi.Comercial && x.Configurado)
                && (!string.IsNullOrWhiteSpace(_s.Empresa.ComercialCarpetaXmlRecibidos) || !string.IsNullOrWhiteSpace(_s.Empresa.ComercialCarpetaXmlEmitidos));
            foreach (var sis in _sistemas)
                Tarjetas.Children.Add(Tarjeta(sis, soloCarpetas && sis.Clave == SistemaCfdi.Comercial));
            Tarjetas.Visibility = _sistemas.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
            Tarjetas.Columns = Math.Max(1, _sistemas.Count);
        }

        private UIElement Tarjeta(SistemaCarga s, bool soloCarpetas)
        {
            var panel = new StackPanel();
            panel.Children.Add(Texto(s.Nombre, "TextoSubtitulo"));

            if (soloCarpetas)
            {
                panel.Children.Add(Texto("Solo carpetas", "TextoRotulo", null, new Thickness(0, 12, 0, 0)));
                panel.Children.Add(Texto("Esta empresa deja los XML en las carpetas de Comercial; no hay conexión directa para comprobar qué falta.", "TextoSecundario", null, new Thickness(0, 4, 0, 0)));
                panel.Children.Add(Boton("Copiar a las carpetas de Comercial", true, async (a, b) => await CopiarCarpetasComercialAsync()));
            }
            else if (!s.Configurado)
            {
                panel.Children.Add(Texto("Sin configurar", "TextoRotulo", null, new Thickness(0, 12, 0, 0)));
                panel.Children.Add(Texto("Falta la conexión de esta empresa con " + s.Nombre + ".", "TextoSecundario", null, new Thickness(0, 4, 0, 0)));
                panel.Children.Add(Boton("Configurar en Ajustes", true, (a, b) => _ir("ajustes:empresas")));
            }
            else if (!s.Ok)
            {
                panel.Children.Add(Texto("No se pudo leer", "TextoRotulo", null, new Thickness(0, 12, 0, 0)));
                panel.Children.Add(Texto(string.IsNullOrWhiteSpace(s.Mensaje) ? "Todavía no se ha comprobado." : s.Mensaje, "TextoSecundario", P("PincelCritico"), new Thickness(0, 4, 0, 0)));
                panel.Children.Add(Boton("Comprobar ahora", true, async (a, b) => await VerificarAsync()));
            }
            else
            {
                panel.Children.Add(Texto("Por cargar", "TextoRotulo", null, new Thickness(0, 12, 0, 0)));
                panel.Children.Add(Texto(s.Falta.ToString("N0"), "TextoCifra", P(s.Falta > 0 ? "PincelAviso" : "PincelOk"), new Thickness(0, 2, 0, 0)));
                panel.Children.Add(Texto("Ya están: " + s.Tiene.ToString("N0"), "TextoSecundario"));
                if (s.Clave == SistemaCfdi.Comercial)
                {
                    if (s.Falta > 0) panel.Children.Add(Texto("No están en la lista de XML de Comercial.", "TextoTenue", null, new Thickness(0, 2, 0, 0)));
                    panel.Children.Add(Texto(s.ConDocumento.ToString("N0") + " con documento", "TextoTenue"));
                    if (_sistemas.Count > 0 && TabSinDoc.Visibility == Visibility.Visible)
                        panel.Children.Add(Boton("Ver los que no tienen documento", false, (a, b) => TabSinDoc.IsChecked = true, new Thickness(0, 8, 0, 0)));
                    if (s.CanceladosPorRevisar > 0)
                        panel.Children.Add(Boton(s.CanceladosPorRevisar.ToString("N0") + " cancelados con documento por revisar", false, (a, b) => TabCancel.IsChecked = true, new Thickness(0, 2, 0, 0)));
                }
                else if (s.Clave == SistemaCfdi.Add)
                {
                    if (s.Falta > 0) panel.Children.Add(Texto("No están en el ADD de Contabilidad.", "TextoTenue", null, new Thickness(0, 2, 0, 0)));
                    if (s.ConPoliza + s.SinPoliza > 0) panel.Children.Add(Texto(s.ConPoliza.ToString("N0") + " con póliza · " + s.SinPoliza.ToString("N0") + " sin póliza", "TextoTenue"));
                    if (s.Rechazados > 0)
                        panel.Children.Add(Texto(s.Rechazados.ToString("N0") + " los rechazó CONTPAQi", "TextoSecundario", P("PincelCritico"), new Thickness(0, 6, 0, 0)));
                }
                else if (s.Clave == SistemaCfdi.Premium)
                {
                    if (s.Falta > 0) panel.Children.Add(Texto("No están en el ADD de Comercial Premium.", "TextoTenue", null, new Thickness(0, 2, 0, 0)));
                }
                AgregarAccionPrincipal(panel, s);
            }
            if (s.Verificado.HasValue) panel.Children.Add(Texto("Comprobado " + Hace(s.Verificado), "TextoTenue", null, new Thickness(0, 12, 0, 0)));
            return new Border { Style = (Style)FindResource("Tarjeta"), Margin = new Thickness(0, 0, 14, 0), Padding = new Thickness(22, 18, 22, 18), Child = panel };
        }

        // UNA acción principal por tarjeta, según lo que haya pendiente.
        private void AgregarAccionPrincipal(StackPanel panel, SistemaCarga s)
        {
            if (s.Clave == SistemaCfdi.Comercial)
            {
                if (s.Falta > 0 && !string.IsNullOrWhiteSpace(_s.Empresa.ComercialConexionSql))
                    panel.Children.Add(Boton("Cargar los " + s.Falta.ToString("N0") + " pendientes", true, async (a, b) => await ImportarComercialAsync()));
                else if (s.Falta > 0 && (!string.IsNullOrWhiteSpace(_s.Empresa.ComercialCarpetaXmlRecibidos) || !string.IsNullOrWhiteSpace(_s.Empresa.ComercialCarpetaXmlEmitidos)))
                    panel.Children.Add(Boton("Copiar los " + s.Falta.ToString("N0") + " a la carpeta de Comercial", true, async (a, b) => await CopiarCarpetasComercialAsync()));
                else if (s.Falta > 0)
                    panel.Children.Add(Boton("Revisar los " + s.Falta.ToString("N0"), true, (a, b) => MostrarFaltantes("FaltaComercial")));
                else if (s.CanceladosPorRevisar > 0)
                    panel.Children.Add(Boton("Revisar los " + s.CanceladosPorRevisar.ToString("N0") + " cancelados", true, (a, b) => TabCancel.IsChecked = true));
            }
            else if (s.Clave == SistemaCfdi.Add)
            {
                if (s.Falta > 0) panel.Children.Add(Boton("Cargar los " + s.Falta.ToString("N0") + " pendientes", true, async (a, b) => await CargarAddAsync()));
                else if (s.Rechazados > 0) panel.Children.Add(Boton("Ver por qué se rechazaron", true, (a, b) => TabRechazados.IsChecked = true));
            }
            else if (s.Clave == SistemaCfdi.Premium)
            {
                if (s.Falta > 0 && !string.IsNullOrWhiteSpace(BrosSatDb.ObtenerPremium(_s.Conn, Rfc)?.Usuario))
                    panel.Children.Add(Boton("Cargar los " + s.Falta.ToString("N0") + " pendientes", true, async (a, b) => await CargarPremiumAsync()));
            }
        }

        // Lleva a la lista de comprobantes con ese filtro (Por mes).
        private void MostrarFaltantes(string filtro)
        {
            TabMes.IsChecked = true;
            var item = CmbMostrar.Items.Cast<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == filtro);
            if (item != null) CmbMostrar.SelectedItem = item;
        }

        private static string Hace(DateTime? f)
        {
            if (!f.HasValue) return "";
            var d = DateTime.Now - f.Value;
            return d.TotalMinutes < 1 ? "hace un momento" : d.TotalMinutes < 60 ? "hace " + (int)d.TotalMinutes + " min" : d.TotalHours < 48 ? "hace " + (int)d.TotalHours + " h" : "hace " + (int)d.TotalDays + " días";
        }

        private void PintarAviso()
        {
            if (_s.Perfil.SoloDescargar) { LblVerificacion.Text = "Esta empresa solo descarga y analiza los XML. Para cargar a CONTPAQi, actívalo en Ajustes > Empresas."; return; }
            if (_verif.Count == 0) { LblVerificacion.Text = "Todavía no se ha comprobado qué hay en cada sistema. Pulsa «Comprobar ahora»."; return; }
            var errores = _sistemas.Where(x => x.Configurado && !x.Ok).Select(x => x.Nombre + ": " + (x.Mensaje ?? "error")).ToList();
            var fechas = _sistemas.Where(x => x.Ok && x.Verificado.HasValue).Select(x => x.Verificado.Value).ToList();
            LblVerificacion.Text = errores.Count > 0 ? string.Join("   ·   ", errores) : fechas.Count > 0 ? "Comprobado " + Hace(fechas.Min()) + "." : "";
            LblVerificacion.Foreground = P(errores.Count > 0 ? "PincelCritico" : "PincelTexto2");
        }

        // ---- Tabla por mes ----

        private void PintarTabla()
        {
            // Solo se resalta (ámbar) un número mayor que cero en las columnas de «Faltan»; lo demás va sin círculo.
            Style Est(int n, bool activo) => (Style)FindResource(activo && n > 0 ? "PastillaAviso" : "PastillaSinFondo");
            string N(int n, bool activo) => activo ? n.ToString("N0") : "—";
            bool com = Ok(SistemaCfdi.Comercial), add = Ok(SistemaCfdi.Add), pol = Ok(SistemaCfdi.Polizas);
            GridMapa.ItemsSource = _filas.Select(f => new MapaVista
            {
                Fila = f, Sat = f.SatTotal > 0 ? f.SatTotal.ToString("N0") : "—", Descargados = f.Descargados.ToString("N0"),
                SoloAdd = N(f.SoloSistemas, add), EstiloSoloAdd = (Style)FindResource("PastillaSinFondo"),
                Comercial = N(f.EnComercial, com), Premium = N(f.EnPremium, Ok(SistemaCfdi.Premium)), Add = N(f.EnAdd, add), Poliza = N(f.ConPoliza, pol),
                FaltaAdd = N(f.FaltaAdd, add), FaltaComercial = N(f.FaltaComercial, com), SinPoliza = N(f.SinPoliza, pol),
                EstiloFaltaAdd = Est(f.FaltaAdd, add), EstiloFaltaComercial = Est(f.FaltaComercial, com), EstiloSinPoliza = Est(f.SinPoliza, pol)
            }).ToList();
        }

        // ---- Detalle de comprobantes ----

        private MapaFila Seleccion => (GridMapa.SelectedItem as MapaVista)?.Fila;

        private string FiltroActual => (CmbMostrar.SelectedItem as ComboBoxItem)?.Tag as string ?? "Todos";

        // Solo se ofrecen los filtros que tienen sentido con lo que la empresa usa y con lo que se pudo leer.
        private void LlenarFiltroDetalle()
        {
            string previo = FiltroActual;
            int distintos = _filas.Sum(f => f.TotalDistinto);
            var items = new List<(string tag, string texto)> { ("Todos", "Todos los comprobantes") };
            if (Ok(SistemaCfdi.Add)) items.Add(("FaltaAdd", "Faltan en el ADD"));
            if (Ok(SistemaCfdi.Add) && _filas.Any(f => f.SoloSistemas > 0)) items.Add(("SoloSistemas", "Solo en el ADD"));
            if (Ok(SistemaCfdi.Comercial)) items.Add(("FaltaComercial", "Faltan en Comercial"));
            if ((Ok(SistemaCfdi.Comercial) || Ok(SistemaCfdi.Premium)) && distintos > 0) items.Add(("TotalDistinto", "Total distinto (" + distintos.ToString("N0") + ")"));
            if (Ok(SistemaCfdi.Polizas)) items.Add(("SinPoliza", "Sin póliza"));
            CmbMostrar.SelectionChanged -= Filtro_Changed;
            CmbMostrar.Items.Clear();
            foreach (var (tag, texto) in items) CmbMostrar.Items.Add(new ComboBoxItem { Tag = tag, Content = texto });
            // La primera vez se abre en lo que más interesa: lo que falta en el ADD (o en Comercial); después se respeta la elección.
            string elegir = previo != "Todos" && items.Any(i => i.tag == previo) ? previo
                : previo == "Todos" && _primeraVez ? (Ok(SistemaCfdi.Add) && _filas.Sum(f => f.FaltaAdd) > 0 ? "FaltaAdd" : Ok(SistemaCfdi.Comercial) && _filas.Sum(f => f.FaltaComercial) > 0 ? "FaltaComercial" : "Todos")
                : "Todos";
            _primeraVez = false;
            CmbMostrar.SelectedItem = CmbMostrar.Items.Cast<ComboBoxItem>().First(i => (string)i.Tag == elegir);
            CmbMostrar.SelectionChanged += Filtro_Changed;
        }
        private bool _primeraVez = true;

        private void GridMapa_SelectionChanged(object sender, SelectionChangedEventArgs e) { if (!_cargando) CargarDetalle(); }
        private void Filtro_Changed(object sender, RoutedEventArgs e) { if (IsLoaded && !_cargando) CargarDetalle(); }
        private void Mas_Changed(object sender, RoutedEventArgs e) { if (IsLoaded) AplicarPerfil(); }
        private void ChkNomina_Changed(object sender, RoutedEventArgs e) { if (IsLoaded) Cargar(); }

        private void CargarDetalle()
        {
            try
            {
                var sel = Seleccion;
                var lista = MapaCfdi.ObtenerCfdis(_s.Conn, Rfc, IncluirNomina, FiltroActual, sel?.Anio, sel?.Mes, sel?.Tipo, LimiteDetalle);
                GridDetalle.ItemsSource = lista;
                string donde = sel == null ? "Todos los meses" : sel.MesTexto + " · " + sel.Tipo;
                LblAlcance.Text = donde + " · " + lista.Count.ToString("N0") + " comprobantes" + (lista.Count >= LimiteDetalle ? " (los primeros " + LimiteDetalle.ToString("N0") + ")" : "") + " · doble clic para ver el detalle";
            }
            catch (Exception ex) { LblAlcance.Text = "No se pudo leer el detalle: " + ex.Message; }
        }

        private void GridDetalle_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            if (!(GridDetalle.SelectedItem is MapaCfdiFila f)) return;
            if (f.Externo)
            {
                MessageBox.Show(Ventana, "Este comprobante está en el ADD de Contabilidad pero todavía no lo has descargado del SAT, así que no hay XML ni detalle.\n\n" +
                    "Descarga el mes " + f.Fecha.ToString("yyyy-MM") + " en «Descargas del SAT» > Nueva descarga.", "Cargar a CONTPAQi", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            new CfdiDetalleWindow(_s.Conn, f.CfdiId) { Owner = Ventana }.Show();
        }

        // ---- Pestañas de detalle ----

        private void Tab_Checked(object sender, RoutedEventArgs e)
        {
            if (VistaRechazados == null) return;   // durante la carga
            VistaMes.Visibility = TabMes.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            VistaSinDoc.Visibility = TabSinDoc.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            VistaCancel.Visibility = TabCancel.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            VistaRechazados.Visibility = TabRechazados.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            if (TabSinDoc.IsChecked == true && _vinculos == null) { _vinculos = new PaginaVinculos(_s); VistaSinDoc.Content = _vinculos; VistaSinDoc.Height = 460; }
            if (TabCancel.IsChecked == true && _cancelaciones == null) { _cancelaciones = new PaginaCancelaciones(_s); VistaCancel.Content = _cancelaciones; VistaCancel.Height = 460; }
            if (TabRechazados.IsChecked == true) CargarRechazados();
        }

        private void CargarRechazados()
        {
            var lista = ResumenCarga.RechazadosAdd(_s.Conn, Rfc) ?? new List<ResumenCarga.Rechazo>();
            GridRechazados.ItemsSource = lista.Select(r => new RechazoVista { R = r }).ToList();
            VacioRechazados.Visibility = lista.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private void GridRechazados_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            if (!(GridRechazados.SelectedItem is RechazoVista v)) return;
            try
            {
                using (var cmd = new Microsoft.Data.SqlClient.SqlCommand("SELECT CfdiID FROM CfdiRecibido WHERE UUID=@u", _s.Conn))
                {
                    cmd.Parameters.AddWithValue("@u", v.R.Uuid);
                    var id = cmd.ExecuteScalar();
                    if (id != null && id != DBNull.Value) new CfdiDetalleWindow(_s.Conn, Convert.ToInt32(id)) { Owner = Ventana }.Show();
                }
            }
            catch { }
        }

        // ---- Comprobar ----

        private void Bloquear(bool bloqueado)
        {
            _ocupado = bloqueado;
            BtnComprobar.IsEnabled = !bloqueado; ChkNomina.IsEnabled = !bloqueado; Tarjetas.IsEnabled = !bloqueado;
            Cursor = bloqueado ? System.Windows.Input.Cursors.Wait : System.Windows.Input.Cursors.Arrow;
        }

        private void Estado(string texto) => Dispatcher.Invoke(() => { LblVerificacion.Foreground = P("PincelTexto2"); LblVerificacion.Text = texto; });

        private async void BtnComprobar_Click(object sender, RoutedEventArgs e) => await VerificarAsync();

        private async Task VerificarAsync()
        {
            if (_ocupado) return;
            Bloquear(true);
            try
            {
                var empresa = Sesion.AFila(_s.Empresa);
                await Task.Run(() => MapaCfdi.VerificarTodoAsync(_s.Conn, empresa, Estado).GetAwaiter().GetResult());
            }
            catch (Exception ex) { MessageBox.Show(Ventana, "No se pudo comprobar:\n\n" + ex.Message, "Cargar a CONTPAQi", MessageBoxButton.OK, MessageBoxImage.Warning); }
            finally { Bloquear(false); Cargar(); _s.CalcularResumen(); }
        }

        // ---- Cargas (todo lo pendiente de cada sistema) ----

        private List<MapaCfdiFila> Faltantes(string filtro) =>
            MapaCfdi.ObtenerCfdis(_s.Conn, Rfc, IncluirNomina, filtro, null, null, null, 1000000);

        private async Task CargarAddAsync()
        {
            if (_ocupado) return;
            var cfg = BrosSatDb.ObtenerContabilidad(_s.Conn, Rfc);
            if (cfg == null) { MessageBox.Show(Ventana, "Esta empresa no tiene Contabilidad configurada. Configúrala en Ajustes > Empresas.", "Cargar a CONTPAQi", MessageBoxButton.OK, MessageBoxImage.Information); return; }
            var faltan = Faltantes("FaltaAdd");
            if (faltan.Count == 0) { MessageBox.Show(Ventana, "No falta ningún comprobante vigente en el ADD.", "Cargar a CONTPAQi", MessageBoxButton.OK, MessageBoxImage.Information); return; }
            double minutos = faltan.Count / 50.0;
            string tiempo = minutos < 1 ? "menos de un minuto" : minutos < 90 ? "unos " + (int)Math.Ceiling(minutos) + " minutos" : "unas " + Math.Round(minutos / 60.0, 1) + " horas";
            if (MessageBox.Show(Ventana, "Se cargarán " + faltan.Count.ToString("N0") + " comprobantes al ADD de Contabilidad.\n\n" +
                "CONTPAQi procesa unos 50 por minuto: " + tiempo + ". Mientras trabaja puedes seguir usando la aplicación.\n\n¿Continuar?", "Cargar al ADD", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;

            Bloquear(true);
            try
            {
                var uuids = new HashSet<Guid>(faltan.Select(f => f.Uuid));
                var r = await Task.Run(() => ContabilidadAdd.CargarAsync(_s.Conn, Rfc, cfg, Estado, 0, uuids));
                if (!r.Exito) MessageBox.Show(Ventana, "No se pudo cargar al ADD:\n\n" + r.Error, "Cargar a CONTPAQi", MessageBoxButton.OK, MessageBoxImage.Warning);
                else MessageBox.Show(Ventana, r.Cargados.ToString("N0") + " comprobantes cargados al ADD." + (r.NoSeCargaron > 0 ? "\n" + r.NoSeCargaron + " no se pudieron cargar (CONTPAQi los rechazó; mira «Rechazados por el ADD»)." : ""), "Cargar a CONTPAQi", MessageBoxButton.OK, MessageBoxImage.Information);
                var empresa = Sesion.AFila(_s.Empresa);
                Estado("Leyendo de nuevo el ADD…");
                await Task.Run(() => { MapaCfdi.VerificarUnoAsync(_s.Conn, empresa, SistemaCfdi.Add).GetAwaiter().GetResult(); MapaCfdi.VerificarUnoAsync(_s.Conn, empresa, SistemaCfdi.Polizas).GetAwaiter().GetResult(); });
            }
            catch (Exception ex) { MessageBox.Show(Ventana, "No se pudo cargar:\n\n" + ex.Message, "Cargar a CONTPAQi", MessageBoxButton.OK, MessageBoxImage.Error); }
            finally { Bloquear(false); Cargar(); _s.CalcularResumen(); }
        }

        private async Task CargarPremiumAsync()
        {
            if (_ocupado) return;
            var cfg = BrosSatDb.ObtenerPremium(_s.Conn, Rfc);
            if (cfg == null || string.IsNullOrWhiteSpace(cfg.Usuario)) { MessageBox.Show(Ventana, "Falta el usuario de Premium. Configúralo en Ajustes > Empresas.", "Cargar a CONTPAQi", MessageBoxButton.OK, MessageBoxImage.Information); return; }
            var faltan = Faltantes("FaltaPremium");
            if (faltan.Count == 0) { MessageBox.Show(Ventana, "No falta ningún comprobante vigente en Premium.", "Cargar a CONTPAQi", MessageBoxButton.OK, MessageBoxImage.Information); return; }
            if (MessageBox.Show(Ventana, "Se cargarán " + faltan.Count.ToString("N0") + " comprobantes al ADD de Comercial Premium.\n\nCONTPAQi procesa unos 50 por minuto. Mientras trabaja puedes seguir usando la aplicación.\n\n¿Continuar?", "Cargar a Premium", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;

            Bloquear(true);
            try
            {
                var uuids = new HashSet<Guid>(faltan.Select(f => f.Uuid));
                var r = await Task.Run(() => ComercialPremium.CargarAsync(_s.Conn, Rfc, cfg, Estado, 0, uuids));
                if (!r.Exito) MessageBox.Show(Ventana, "No se pudo cargar a Premium:\n\n" + r.Error, "Cargar a CONTPAQi", MessageBoxButton.OK, MessageBoxImage.Warning);
                else MessageBox.Show(Ventana, r.Cargados.ToString("N0") + " comprobantes cargados al ADD de Premium." + (r.NoSeCargaron > 0 ? "\n" + r.NoSeCargaron + " no se pudieron cargar (CONTPAQi los rechazó)." : ""), "Cargar a CONTPAQi", MessageBoxButton.OK, MessageBoxImage.Information);
                Estado("Leyendo de nuevo Premium…");
                var empresa = Sesion.AFila(_s.Empresa);
                await Task.Run(() => MapaCfdi.VerificarUnoAsync(_s.Conn, empresa, SistemaCfdi.Premium).GetAwaiter().GetResult());
            }
            catch (Exception ex) { MessageBox.Show(Ventana, "No se pudo cargar:\n\n" + ex.Message, "Cargar a CONTPAQi", MessageBoxButton.OK, MessageBoxImage.Error); }
            finally { Bloquear(false); Cargar(); _s.CalcularResumen(); }
        }

        private async Task ImportarComercialAsync()
        {
            if (_ocupado) return;
            var emp = _s.Empresa;
            if (string.IsNullOrWhiteSpace(emp.ComercialConexionSql)) { MessageBox.Show(Ventana, "Esta empresa no tiene conexión directa a Comercial. Configúrala en Ajustes > Empresas.", "Cargar a CONTPAQi", MessageBoxButton.OK, MessageBoxImage.Information); return; }
            var faltan = Faltantes("FaltaComercial");
            if (faltan.Count == 0) { MessageBox.Show(Ventana, "No falta ningún comprobante vigente en la lista de Comercial.", "Cargar a CONTPAQi", MessageBoxButton.OK, MessageBoxImage.Information); return; }
            if (MessageBox.Show(Ventana, "Se agregarán " + faltan.Count.ToString("N0") + " comprobantes a la lista de XML de Comercial.\n\nNo se crea ningún documento ni póliza.", "Cargar a Comercial", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;

            Bloquear(true);
            try
            {
                var empresa = Sesion.AFila(emp);
                var uuids = new HashSet<Guid>(faltan.Select(f => f.Uuid));
                var r = await Task.Run(() => ComercialSync.SincronizarUuidsAsync(_s.Conn, empresa, uuids, Estado));
                string msg = (r.ImportadosRecibidos + r.ImportadosEmitidos).ToString("N0") + " comprobantes agregados a la lista de Comercial.";
                if (r.SinArchivoEnDisco > 0) msg += "\n" + r.SinArchivoEnDisco + " sin XML en disco (se omitieron).";
                if (r.Errores > 0) msg += "\n" + r.Errores + " con error (mira Ajustes > Actividad).";
                MessageBox.Show(Ventana, msg, "Cargar a CONTPAQi", MessageBoxButton.OK, r.Errores > 0 ? MessageBoxImage.Warning : MessageBoxImage.Information);
                Estado("Leyendo de nuevo Comercial…");
                await Task.Run(() => MapaCfdi.VerificarUnoAsync(_s.Conn, empresa, SistemaCfdi.Comercial).GetAwaiter().GetResult());
            }
            catch (Exception ex) { MessageBox.Show(Ventana, "No se pudo cargar:\n\n" + ex.Message, "Cargar a CONTPAQi", MessageBoxButton.OK, MessageBoxImage.Error); }
            finally { Bloquear(false); Cargar(); _s.CalcularResumen(); }
        }

        // Empresa que solo usa las carpetas de Comercial (sin conexión directa): copia los XML a esas carpetas.
        private async Task CopiarCarpetasComercialAsync()
        {
            if (_ocupado) return;
            var emp = _s.Empresa;
            Bloquear(true);
            try
            {
                var fila = new EmpresaFila
                {
                    RFC = emp.RFC, Nombre = emp.Nombre, ComercialCarpetaXmlRecibidos = emp.ComercialCarpetaXmlRecibidos,
                    ComercialCarpetaXmlEmitidos = emp.ComercialCarpetaXmlEmitidos, ComercialConexionSql = emp.ComercialConexionSql
                };
                var r = await Task.Run(() => ComercialSync.SincronizarTodoAsync(_s.Conn, fila).GetAwaiter().GetResult());
                string mensaje = (r.ImportadosRecibidos + r.ImportadosEmitidos) + " comprobantes importados directo a Comercial, " + (r.CopiadosRecibidos + r.CopiadosEmitidos) + " copiados a la carpeta.";
                if (r.SinArchivoEnDisco > 0) mensaje += "\n" + r.SinArchivoEnDisco + " sin XML en disco (se omitieron).";
                if (r.Errores > 0) mensaje += "\n" + r.Errores + " con error (mira Ajustes > Actividad).";
                MessageBox.Show(Ventana, mensaje, "Cargar a CONTPAQi", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex) { MessageBox.Show(Ventana, "No se pudo copiar:\n\n" + ex.Message, "Cargar a CONTPAQi", MessageBoxButton.OK, MessageBoxImage.Error); }
            finally { Bloquear(false); Cargar(); }
        }

        // ---- Exportar ----

        private void BtnExportar_Click(object sender, RoutedEventArgs e)
        {
            if (_filas.Count == 0) { MessageBox.Show(Ventana, "No hay nada que exportar todavía.", "Cargar a CONTPAQi", MessageBoxButton.OK, MessageBoxImage.Information); return; }
            var dlg = new Microsoft.Win32.SaveFileDialog { Filter = "Excel (*.xlsx)|*.xlsx", FileName = "cargas_" + Rfc + "_" + DateTime.Today.ToString("yyyyMMdd") + ".xlsx" };
            if (dlg.ShowDialog(Ventana) != true) return;
            try
            {
                Cursor = System.Windows.Input.Cursors.Wait;
                using (var wb = new XLWorkbook())
                {
                    var ws = wb.AddWorksheet("Por mes");
                    string[] cab = { "Mes", "Tipo", "SAT reporta", "SAT vigentes", "Tus XML", "Solo en el ADD", "XML en disco", "En Comercial", "Con documento", "En Premium", "En el ADD", "Con póliza", "Faltan en el ADD", "Faltan en Comercial", "Sin póliza" };
                    for (int i = 0; i < cab.Length; i++) ws.Cell(1, i + 1).Value = cab[i];
                    int r = 2;
                    foreach (var f in _filas)
                    {
                        object[] v = { f.MesTexto, f.Tipo, f.SatTotal, f.SatVigentes, f.Descargados, f.SoloSistemas, f.EnDisco, f.EnComercial, f.ConDocumento, f.EnPremium, f.EnAdd, f.ConPoliza, f.FaltaAdd, f.FaltaComercial, f.SinPoliza };
                        for (int i = 0; i < v.Length; i++) ws.Cell(r, i + 1).Value = XLCellValue.FromObject(v[i]);
                        r++;
                    }
                    Encabezado(ws, cab.Length);

                    var ws2 = wb.AddWorksheet("Comprobantes");
                    string[] cab2 = { "Fecha", "Dirección", "Tipo", "Contraparte", "Serie/Folio", "Total", "Estatus SAT", "XML", "Comercial", "Premium", "ADD", "Pólizas", "UUID" };
                    for (int i = 0; i < cab2.Length; i++) ws2.Cell(1, i + 1).Value = cab2[i];
                    int r2 = 2;
                    foreach (var c in MapaCfdi.ObtenerCfdis(_s.Conn, Rfc, IncluirNomina, "Todos", null, null, null, 1000000))
                    {
                        ws2.Cell(r2, 1).Value = c.Fecha; ws2.Cell(r2, 1).Style.DateFormat.Format = "yyyy-mm-dd";
                        ws2.Cell(r2, 2).Value = c.Direccion; ws2.Cell(r2, 3).Value = c.TipoComprobante; ws2.Cell(r2, 4).Value = c.Contraparte; ws2.Cell(r2, 5).Value = c.SerieFolio;
                        ws2.Cell(r2, 6).Value = c.Total; ws2.Cell(r2, 6).Style.NumberFormat.Format = "#,##0.00"; ws2.Cell(r2, 7).Value = c.Estatus; ws2.Cell(r2, 8).Value = c.Disco;
                        ws2.Cell(r2, 9).Value = c.Comercial; ws2.Cell(r2, 10).Value = c.Premium; ws2.Cell(r2, 11).Value = c.Add; ws2.Cell(r2, 12).Value = c.Polizas; ws2.Cell(r2, 13).Value = c.UuidTexto;
                        r2++;
                    }
                    Encabezado(ws2, cab2.Length);
                    wb.SaveAs(dlg.FileName);
                }
                Cursor = System.Windows.Input.Cursors.Arrow;
                MessageBox.Show(Ventana, "Archivo guardado:\n" + dlg.FileName, "Cargar a CONTPAQi", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex) { Cursor = System.Windows.Input.Cursors.Arrow; MessageBox.Show(Ventana, "No se pudo exportar:\n\n" + ex.Message, "Cargar a CONTPAQi", MessageBoxButton.OK, MessageBoxImage.Warning); }
        }

        private static void Encabezado(IXLWorksheet ws, int columnas)
        {
            var fila = ws.Range(1, 1, 1, columnas);
            fila.Style.Font.Bold = true; fila.Style.Fill.BackgroundColor = XLColor.FromHtml("#0F2B4A"); fila.Style.Font.FontColor = XLColor.White;
            ws.SheetView.FreezeRows(1);
            ws.Columns().AdjustToContents(1, 200);
        }
    }
}
