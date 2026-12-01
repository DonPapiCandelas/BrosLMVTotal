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

// MainWindow.xaml.cs -- ventana unica: menu lateral + pagina activa. La conexion a la base local, la lista de empresas y la empresa
// activa viven en Sesion y se comparten con todas las paginas. Cerrar la ventana la manda a la bandeja del sistema (el servicio de
// Windows sigue descargando por su cuenta). La contrasena de la FIEL de cada empresa se descifra (DPAPI) solo en memoria, al usarla.

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using BrosLMV.Descargas.Datos;
using BrosLMV.DescargasUI.Controles;
using BrosLMV.DescargasUI.Paginas;
using Microsoft.Data.SqlClient;
using Forms = System.Windows.Forms;

namespace BrosLMV.DescargasUI
{
    internal static class VersionApp
    {
        // Sale de la unica fuente (descargas\VersionDescargas.props) via el ensamblado; no se escribe a mano.
        public static string Actual => BrosLMV.Descargas.Cola.InfoProducto.Version;
    }

    public partial class MainWindow : Window
    {
        private Configuracion _config;
        private SqlConnection _conn;
        private Sesion _sesion;
        private readonly Dictionary<string, UserControl> _paginas = new Dictionary<string, UserControl>();
        private string _claveActual = "inicio";
        private Forms.NotifyIcon _iconoBandeja;
        private bool _saliendoDeVerdad;

        public MainWindow()
        {
            InitializeComponent();
            Loaded += MainWindow_Loaded;
            ConfigurarBandeja();
            LblVersion.Text = "Versión " + VersionApp.Actual;
        }

        // ---- Bandeja del sistema (pedido 2026-08-19: al cerrar, seguir en segundo plano) ----

        private void ConfigurarBandeja()
        {
            _iconoBandeja = new Forms.NotifyIcon
            {
                Icon = System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath),
                Text = "BrosLMV Descargas",
                Visible = false
            };
            _iconoBandeja.DoubleClick += (s, e) => RestaurarDesdeBandeja();

            var menu = new Forms.ContextMenuStrip();
            menu.Items.Add("Abrir BrosLMV Descargas", null, (s, e) => RestaurarDesdeBandeja());
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add("Salir", null, (s, e) => { _saliendoDeVerdad = true; Close(); });
            _iconoBandeja.ContextMenuStrip = menu;
        }

        // Llamado por la segunda instancia (boton de Comercial): trae la ventana al frente y, si viene un RFC dado de alta, abre esa empresa.
        public void MostrarYAbrir(string rfc)
        {
            RestaurarDesdeBandeja();
            Topmost = true; Topmost = false;
            if (string.IsNullOrWhiteSpace(rfc) || _sesion == null) return;
            if (_sesion.Seleccionar(rfc)) Navegar("inicio");
        }

        private void RestaurarDesdeBandeja()
        {
            Show();
            WindowState = WindowState.Normal;
            Activate();
            _iconoBandeja.Visible = false;
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            if (!_saliendoDeVerdad)
            {
                e.Cancel = true;
                Hide();
                _iconoBandeja.Visible = true;
                _iconoBandeja.ShowBalloonTip(3000, "BrosLMV Descargas",
                    "Sigue corriendo en segundo plano. Doble clic aquí para volver a abrirla.", Forms.ToolTipIcon.Info);
                return;
            }
            _iconoBandeja.Visible = false;
            _iconoBandeja.Dispose();
            base.OnClosing(e);
        }

        protected override void OnClosed(EventArgs e)
        {
            _conn?.Dispose();
            base.OnClosed(e);
        }

        // ---- Arranque ----

        private void MainWindow_Loaded(object sender, RoutedEventArgs e)
        {
            _config = Configuracion.Cargar();
            if (_config == null)
            {
                var cw = new ConexionWindow { Owner = this };
                if (cw.ShowDialog() != true) { Close(); return; }
                _config = cw.Resultado;
            }

            try
            {
                EsquemaSql.AsegurarBaseDeDatos(_config.CadenaConexion);
                _conn = new SqlConnection(_config.CadenaConexion);
                _conn.Open();
                EsquemaSql.Asegurar(_conn);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "No se pudo conectar con la base de datos:\n\n" + ex.Message, "BrosLMV Descargas", MessageBoxButton.OK, MessageBoxImage.Error);
                Close();
                return;
            }

            _sesion = new Sesion(_conn, this);
            _sesion.EmpresasRecargadas += () => { foreach (var k in _paginas.Keys.Where(k => k != _claveActual).ToList()) _paginas.Remove(k); PintarSelectorEmpresa(); AplicarPerfilEnMenu(); };
            _sesion.EmpresaCambiada += () => { _paginas.Clear(); PintarSelectorEmpresa(); AplicarPerfilEnMenu(); ActualizarInsignias(); Navegar(_claveActual); ProgramarResumen(); };
            _sesion.ResumenActualizado += ActualizarInsignias;
            _sesion.RecargarEmpresas(string.IsNullOrEmpty(App.RfcInicial) ? null : App.RfcInicial);
            PintarSelectorEmpresa();
            AplicarPerfilEnMenu();
            Navegar(_sesion.Empresas.Count == 0 ? "ajustes:empresas" : "inicio");
            ProgramarResumen();
            AbrirCfdiInicial();
        }

        // --cfdi <UUID>: abre el detalle de ese CFDI (sin bloquear la ventana principal).
        private void AbrirCfdiInicial()
        {
            if (App.UuidInicial == Guid.Empty) return;
            try
            {
                using (var cmd = new Microsoft.Data.SqlClient.SqlCommand("SELECT CfdiID FROM CfdiRecibido WHERE UUID = @u", _conn))
                {
                    cmd.Parameters.AddWithValue("@u", App.UuidInicial);
                    var id = cmd.ExecuteScalar();
                    if (id != null && id != DBNull.Value) new CfdiDetalleWindow(_conn, Convert.ToInt32(id)) { Owner = this }.Show();
                }
            }
            catch { }
        }

        // «Cargar a CONTPAQi» solo tiene sentido si la empresa usa algún sistema de CONTPAQi (Comercial, Contabilidad o Premium).
        private void AplicarPerfilEnMenu()
        {
            bool usaSistemas = _sesion?.Perfil != null && !_sesion.Perfil.SoloDescargar;
            NavCargar.Visibility = usaSistemas ? Visibility.Visible : Visibility.Collapsed;
            if (!usaSistemas && _claveActual == "cargar") { _claveActual = "inicio"; NavInicio.IsChecked = true; }
            PintarPie();
        }

        // El resumen (salud, indicadores, cobertura) se calcula despues de pintar la ventana para que abra de inmediato.
        private void ProgramarResumen()
        {
            if (_sesion?.Empresa == null) return;
            Dispatcher.BeginInvoke(new Action(() =>
            {
                Cursor = System.Windows.Input.Cursors.AppStarting;
                try { _sesion.CalcularResumen(); } catch { } finally { Cursor = System.Windows.Input.Cursors.Arrow; }
            }), System.Windows.Threading.DispatcherPriority.Background);
        }

        // Insignias del menú: XML que faltan por bajar, CFDI por cargar a CONTPAQi y alerta grave de Salud en Ajustes.
        private void ActualizarInsignias()
        {
            var r = _sesion?.Resumen;
            int faltan = r?.Completitud?.Faltan ?? 0;
            Ui.SetInsignia(NavDescargas, faltan > 0 ? (faltan > 999 ? "999+" : faltan.ToString()) : null);
            Ui.SetNivelInsignia(NavDescargas, faltan > 20 ? "critico" : "aviso");
            int porCargar = r?.PorCargar ?? 0;
            Ui.SetInsignia(NavCargar, porCargar > 0 ? (porCargar > 999 ? "999+" : porCargar.ToString()) : null);
            Ui.SetNivelInsignia(NavCargar, "aviso");
            var peor = r == null ? NivelSalud.Ok : r.PeorSalud;
            Ui.SetInsignia(NavAjustes, peor == NivelSalud.Critico ? "!" : null);
            Ui.SetNivelInsignia(NavAjustes, "critico");
        }

        // ---- Selector de empresa ----

        private T Parte<T>(string nombre) where T : class
        {
            BtnEmpresa.ApplyTemplate();
            return BtnEmpresa.Template.FindName(nombre, BtnEmpresa) as T;
        }

        private void PintarSelectorEmpresa()
        {
            var emp = _sesion?.Empresa;
            var txtNom = Parte<TextBlock>("TxtEmpresaNombre"); var txtRfc = Parte<TextBlock>("TxtEmpresaRfc");
            if (txtNom != null) txtNom.Text = emp == null ? "Sin empresas" : emp.Nombre;
            if (txtRfc != null) txtRfc.Text = emp == null ? "Agrega una en Ajustes" : emp.RFC;

            ListaEmpresas.Children.Clear();
            foreach (var x in _sesion?.Empresas ?? new List<EmpresaRow>())
            {
                var activa = emp != null && x.EmpresaID == emp.EmpresaID;
                var fila = new Button
                {
                    Style = (Style)FindResource("Subtle"), HorizontalContentAlignment = HorizontalAlignment.Left, Padding = new Thickness(10, 7, 10, 7), Tag = x,
                    Content = new StackPanel
                    {
                        Children =
                        {
                            new TextBlock { Text = x.Nombre, FontWeight = activa ? FontWeights.SemiBold : FontWeights.Normal, Foreground = (Brush)FindResource("PincelTexto"), TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 190 },
                            new TextBlock { Text = x.RFC, FontSize = 11.5, FontFamily = (FontFamily)FindResource("FuenteMono"), Foreground = (Brush)FindResource("PincelTexto3") }
                        }
                    }
                };
                if (activa) fila.Background = (Brush)FindResource("PincelAcentoSuave");
                fila.Click += (s, e) => { BtnEmpresa.IsChecked = false; _sesion.Seleccionar((EmpresaRow)((Button)s).Tag); };
                ListaEmpresas.Children.Add(fila);
            }
        }

        private void BtnAdministrarEmpresas_Click(object sender, RoutedEventArgs e)
        {
            BtnEmpresa.IsChecked = false;
            Navegar("ajustes:empresas");
        }

        // Pie del menú: vigencia de la e.firma de la empresa activa.
        private void PintarPie()
        {
            var emp = _sesion?.Empresa;
            var info = emp == null ? null : FielInfo.LeerCer(emp.RutaCer);
            LblFirma.Text = info == null ? "" : (info.Vence < DateTime.Now ? "e.firma venció " : "e.firma vence ") + info.Vence.ToString("dd/MM/yyyy");
            double dias = info == null ? 999 : (info.Vence - DateTime.Now).TotalDays;
            LblFirma.Foreground = (Brush)FindResource(dias <= 7 ? "PincelCritico" : dias <= 30 ? "PincelAviso" : "PincelTexto2");
        }

        // ---- Navegación ----

        private void Nav_Checked(object sender, RoutedEventArgs e)
        {
            if (_sesion == null) return;           // el RadioButton inicial se marca antes de conectar
            Navegar((string)((RadioButton)sender).Tag);
        }

        private RadioButton ItemNav(string clave) => LogicalTreeHelperFind<RadioButton>(this).FirstOrDefault(r => (r.Tag as string) == clave);

        private static IEnumerable<T> LogicalTreeHelperFind<T>(DependencyObject raiz) where T : DependencyObject
        {
            foreach (var hijo in LogicalTreeHelper.GetChildren(raiz).OfType<DependencyObject>())
            {
                if (hijo is T t) yield return t;
                foreach (var nieto in LogicalTreeHelperFind<T>(hijo)) yield return nieto;
            }
        }

        // clave = «pagina» o «pagina:destino» (por ejemplo «ajustes:salud»). El destino se lo entrega a la página que lo acepte (INavegable).
        public void Navegar(string clave)
        {
            if (_sesion == null) return;
            string parametro = null;
            int i = clave.IndexOf(':');
            if (i > 0) { parametro = clave.Substring(i + 1); clave = clave.Substring(0, i); }
            _claveActual = clave;
            var item = ItemNav(clave);
            if (item != null && item.IsChecked != true) { _destinoPendiente = parametro; item.IsChecked = true; return; }   // dispara Nav_Checked -> vuelve a entrar aquí ya marcado
            if (parametro == null) parametro = _destinoPendiente;
            _destinoPendiente = null;

            bool requiereEmpresa = clave != "ajustes";
            if (requiereEmpresa && _sesion.Empresa == null) { Contenido.Content = PaginaSinEmpresa(); return; }

            if (!_paginas.TryGetValue(clave, out var pagina))
            {
                pagina = CrearPagina(clave);
                if (pagina == null) return;
                _paginas[clave] = pagina;
            }
            Contenido.Content = pagina;
            if (parametro != null && pagina is INavegable nav) nav.Abrir(parametro);
        }

        private string _destinoPendiente;

        private UserControl CrearPagina(string clave)
        {
            switch (clave)
            {
                case "inicio": return new PaginaInicio(_sesion, Navegar);
                case "comprobantes": return new PaginaCfdi(_sesion);
                case "descargas": return new PaginaDescargas(_sesion);
                case "cargar": return new PaginaCargar(_sesion, Navegar);
                case "reportes": return new PaginaReportes(_sesion);
                case "ajustes": return new PaginaAjustes(_sesion, Navegar);
                default: return null;
            }
        }

        private UserControl PaginaSinEmpresa()
        {
            var boton = new Button { Style = (Style)FindResource("Primary"), Content = "Agregar una empresa", Margin = new Thickness(0, 18, 0, 0), HorizontalAlignment = HorizontalAlignment.Center };
            ui_Glifo(boton, G.Agregar);
            boton.Click += (s, e) => Navegar("ajustes:empresas");
            var contenido = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, MaxWidth = 420 };
            contenido.Children.Add(new TextBlock { Text = "", FontFamily = (FontFamily)FindResource("FuenteIconos"), FontSize = 40, Foreground = (Brush)FindResource("PincelBordeFuerte"), HorizontalAlignment = HorizontalAlignment.Center });
            contenido.Children.Add(new TextBlock { Text = "Aún no hay una empresa", Style = (Style)FindResource("TextoTitulo"), Margin = new Thickness(0, 14, 0, 0), HorizontalAlignment = HorizontalAlignment.Center });
            contenido.Children.Add(new TextBlock { Text = "Agrega su e.firma para descargar sus comprobantes y empezar a trabajar.", Style = (Style)FindResource("TextoSecundario"), TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 6, 0, 0) });
            contenido.Children.Add(boton);
            return new UserControl { Content = contenido };
        }

        private static void ui_Glifo(DependencyObject d, string glifo) => Ui.SetGlifo(d, glifo);
    }
}
