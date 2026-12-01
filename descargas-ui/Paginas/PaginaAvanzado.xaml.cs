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

// PaginaAvanzado.xaml.cs -- lo técnico que no se usa a diario (Ajustes > Avanzado): la base de datos de Descargas y el respaldo cifrado de las
// empresas, el editor de indicadores propios (consultas SQL de solo lectura) y, si la empresa usa Contabilidad, Terceros y cuentas.

using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using BrosLMV.Descargas.Datos;

namespace BrosLMV.DescargasUI.Paginas
{
    public partial class PaginaAvanzado : UserControl
    {
        private readonly Sesion _s;

        internal sealed class IndicadorVista
        {
            internal IndicadorDef Def { get; set; }
            public string Nombre => Def.Nombre;
            public string Descripcion => Def.Descripcion;
            public string NivelTexto => Def.Nivel == NivelIndicador.Critico ? "Revisar primero" : Def.Nivel == NivelIndicador.Aviso ? "Conviene revisar" : "Informativo";
        }

        public PaginaAvanzado(Sesion sesion)
        {
            InitializeComponent();
            _s = sesion;
            TabTerceros.Visibility = _s.Perfil.Contabilidad && _s.Empresa != null ? Visibility.Visible : Visibility.Collapsed;
            LblConexion.Text = _s.Conn.DataSource + " · " + _s.Conn.Database;
        }

        private Window Ventana => Window.GetWindow(this);

        private void Tab_Checked(object sender, RoutedEventArgs e)
        {
            if (VistaTerceros == null) return;   // durante la carga
            VistaBase.Visibility = TabBase.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            VistaIndicadores.Visibility = TabIndicadores.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            VistaTerceros.Visibility = TabTerceros.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            if (TabIndicadores.IsChecked == true) CargarIndicadores();
            if (TabTerceros.IsChecked == true && VistaTerceros.Content == null) VistaTerceros.Content = new PaginaTerceros(_s);
        }

        // ---- Base de datos ----

        private void BtnCambiarConexion_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new ConexionWindow { Owner = Ventana };
            if (dlg.ShowDialog() == true)
                MessageBox.Show(Ventana, "Listo. La nueva conexión se usará la próxima vez que abras la aplicación.", "BrosLMV Descargas", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        // ---- Respaldo de las empresas ----

        private void BtnExportar_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var dlg = new Microsoft.Win32.SaveFileDialog { Filter = "Respaldo BrosLMV (*.brosbk)|*.brosbk", FileName = "empresas_" + DateTime.Today.ToString("yyyyMMdd") + ".brosbk" };
                if (dlg.ShowDialog(Ventana) != true) return;
                var pw = new ContrasenaRespaldoWindow(true, "Contraseña del respaldo") { Owner = Ventana };
                if (pw.ShowDialog() != true) return;
                int n = Respaldo.Exportar(_s.Conn, dlg.FileName, pw.Contrasena);
                MessageBox.Show(Ventana, n + " empresa(s) respaldadas en:\n" + dlg.FileName + "\n\nGuarda el archivo y la contraseña en lugares distintos.", "BrosLMV Descargas", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex) { MessageBox.Show(Ventana, ex.Message, "BrosLMV Descargas", MessageBoxButton.OK, MessageBoxImage.Warning); }
        }

        private void BtnImportar_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "Respaldo BrosLMV (*.brosbk)|*.brosbk" };
                if (dlg.ShowDialog(Ventana) != true) return;
                var pw = new ContrasenaRespaldoWindow(false, "Contraseña del respaldo") { Owner = Ventana };
                if (pw.ShowDialog() != true) return;
                string destino = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "BrosLMV", "Descargas", "fiel");
                int n = Respaldo.Importar(_s.Conn, dlg.FileName, pw.Contrasena, destino);
                _s.RecargarEmpresas();
                MessageBox.Show(Ventana, n + " empresa(s) restauradas. Los archivos de la e.firma quedaron en:\n" + destino, "BrosLMV Descargas", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex) { MessageBox.Show(Ventana, ex.Message, "BrosLMV Descargas", MessageBoxButton.OK, MessageBoxImage.Warning); }
        }

        // ---- Indicadores propios ----

        private void CargarIndicadores()
        {
            var lista = Indicadores.Personalizados(_s.Conn).Select(d => new IndicadorVista { Def = d }).ToList();
            GridIndicadores.ItemsSource = lista;
            VacioIndicadores.Visibility = lista.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private void EditarIndicador(IndicadorDef def)
        {
            var hoy = DateTime.Today;
            var ed = new IndicadorEditorWindow(_s.Conn, def, _s.Empresa.RFC, new DateTime(hoy.Year, 1, 1), hoy.AddDays(1)) { Owner = Ventana };
            if (ed.ShowDialog() == true) { CargarIndicadores(); _s.CalcularResumen(); }
        }

        private void BtnNuevoIndicador_Click(object sender, RoutedEventArgs e) => EditarIndicador(null);
        private void BtnEditarIndicador_Click(object sender, RoutedEventArgs e) { if (GridIndicadores.SelectedItem is IndicadorVista v) EditarIndicador(v.Def); }
        private void GridIndicadores_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e) { if (GridIndicadores.SelectedItem is IndicadorVista v) EditarIndicador(v.Def); }

        private void BtnEliminarIndicador_Click(object sender, RoutedEventArgs e)
        {
            if (!(GridIndicadores.SelectedItem is IndicadorVista v)) { MessageBox.Show(Ventana, "Selecciona primero un indicador de la lista.", "BrosLMV Descargas", MessageBoxButton.OK, MessageBoxImage.Information); return; }
            if (MessageBox.Show(Ventana, "¿Eliminar el indicador «" + v.Nombre + "»?", "BrosLMV Descargas", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            Indicadores.EliminarPersonalizado(_s.Conn, v.Def.PersonalizadoID);
            CargarIndicadores(); _s.CalcularResumen();
        }
    }
}
