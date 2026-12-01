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

// PaginaEmpresas.xaml.cs -- catalogo de empresas (dentro de Ajustes): alta y edicion con el asistente, baja y la vigencia de cada e.firma.
// El respaldo cifrado de las empresas vive en Ajustes > Avanzado.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography.X509Certificates;
using System.Windows;
using System.Windows.Controls;
using BrosLMV.Descargas.Datos;

namespace BrosLMV.DescargasUI.Paginas
{
    public partial class PaginaEmpresas : UserControl
    {
        private readonly Sesion _s;
        private readonly Action<string> _navegar;

        // Fila de la tabla: la empresa y lo que se muestra de ella ya calculado.
        public sealed class EmpresaVista
        {
            public EmpresaRow Fila { get; set; }
            public string TextoFirma { get; set; }
            public Style EstiloFirma { get; set; }
            public string TextoComercial { get; set; }
            public string TextoContabilidad { get; set; }
            public string TextoCfdi => Fila.TotalCfdi.ToString("N0");
            public Visibility VisibleActiva { get; set; }
        }

        public PaginaEmpresas(Sesion sesion, Action<string> navegar)
        {
            InitializeComponent();
            _s = sesion; _navegar = navegar;
            Loaded += (s, e) => Pintar();
        }

        private Window Ventana => Window.GetWindow(this);

        private void Pintar()
        {
            var filas = _s.Empresas.Select(Vista).ToList();
            GridEmpresas.ItemsSource = filas;
            Vacio.Visibility = filas.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private EmpresaVista Vista(EmpresaRow e)
        {
            string texto; string estilo;
            try
            {
                if (string.IsNullOrWhiteSpace(e.RutaCer) || !File.Exists(e.RutaCer)) { texto = "Falta el archivo .cer"; estilo = "PastillaAviso"; }
                else
                {
                    using (var cer = new X509Certificate2(e.RutaCer))
                    {
                        int dias = (int)Math.Floor((cer.NotAfter - DateTime.Now).TotalDays);
                        if (dias < 0) { texto = "Venció el " + cer.NotAfter.ToString("dd/MM/yyyy"); estilo = "PastillaCritica"; }
                        else if (dias <= 7) { texto = "Vence en " + dias + (dias == 1 ? " día" : " días"); estilo = "PastillaCritica"; }
                        else if (dias <= 30) { texto = "Vence en " + dias + " días"; estilo = "PastillaAviso"; }
                        else { texto = "Vence " + cer.NotAfter.ToString("dd/MM/yyyy"); estilo = "PastillaOk"; }
                    }
                }
            }
            catch { texto = "No se pudo leer"; estilo = "PastillaAviso"; }

            var perfil = BrosSatDb.ObtenerPerfil(_s.Conn, e.RFC);
            string comercial = !perfil.ComercialPro ? "No aplica" : !string.IsNullOrWhiteSpace(e.ComercialConexionSql) ? "Conectada (directo)"
                : (!string.IsNullOrWhiteSpace(e.ComercialCarpetaXmlRecibidos) || !string.IsNullOrWhiteSpace(e.ComercialCarpetaXmlEmitidos)) ? "Solo carpetas" : "Sin configurar";
            string contabilidad;
            try { var cc = BrosSatDb.ObtenerContabilidad(_s.Conn, e.RFC); contabilidad = !perfil.Contabilidad ? "No aplica" : cc == null ? "Sin configurar" : (cc.CargaAutomatica ? "Automática · " : "Manual · ") + cc.BaseDatos; }
            catch { contabilidad = "Sin configurar"; }
            return new EmpresaVista
            {
                Fila = e, TextoFirma = texto, EstiloFirma = (Style)FindResource(estilo), TextoComercial = comercial, TextoContabilidad = contabilidad,
                VisibleActiva = _s.Empresa != null && _s.Empresa.EmpresaID == e.EmpresaID ? Visibility.Visible : Visibility.Collapsed
            };
        }

        private EmpresaRow Seleccionada() => (GridEmpresas.SelectedItem as EmpresaVista)?.Fila;

        private void GridEmpresas_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            var sel = Seleccionada();
            if (sel == null) return;
            _s.Seleccionar(sel);
            _navegar("inicio");
        }

        private void BtnUsar_Click(object sender, RoutedEventArgs e)
        {
            _s.Seleccionar((EmpresaRow)((Button)sender).Tag);
            _navegar("inicio");
        }

        public void NuevaEmpresa() => BtnAgregarEmpresa_Click(null, null);

        private void BtnAgregarEmpresa_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new EmpresaWindow(_s.Conn) { Owner = Ventana };
            if (dlg.ShowDialog() == true) { _s.RecargarEmpresas(); Pintar(); }
        }

        private void BtnEditar_Click(object sender, RoutedEventArgs e)
        {
            var fila = (EmpresaRow)((Button)sender).Tag;
            // Se abre en el paso que corresponde: la e.firma si falta o venció; si no, la conexión con CONTPAQi.
            var info = FielInfo.LeerCer(fila.RutaCer);
            int paso = info == null || info.Vence < DateTime.Now ? 1 : 3;
            var dlg = new EmpresaWindow(_s.Conn, Sesion.AFila(fila), paso) { Owner = Ventana };
            if (dlg.ShowDialog() == true) { _s.RecargarEmpresas(); Pintar(); }
        }

        private void BtnEliminar_Click(object sender, RoutedEventArgs e)
        {
            var fila = (EmpresaRow)((Button)sender).Tag;
            var r = MessageBox.Show(Ventana, "¿Quitar «" + fila.Nombre + "» de la lista?\n\nNo se borran los comprobantes ya descargados; solo se quita la e.firma guardada.",
                "Confirmar", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (r != MessageBoxResult.Yes) return;
            BrosSatDb.EliminarEmpresa(_s.Conn, fila.EmpresaID);
            _s.RecargarEmpresas(); Pintar();
        }
    }
}
