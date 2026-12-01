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

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using ClosedXML.Excel;
using Microsoft.Data.SqlClient;
using Microsoft.Win32;
using BrosLMV.Descargas.Datos;

namespace BrosLMV.DescargasUI.Paginas
{
    // Vista de consulta completa: buscador, recibidos/emitidos, mes y, plegados, los demás filtros. Las acciones (copiar XML, Excel, crear
    // documento) solo aparecen con comprobantes marcados.
    public partial class PaginaCfdi : UserControl
    {
        private readonly SqlConnection _conn;
        private readonly EmpresaRow _empresa;
        private List<CfdiFila> _cfdis = new List<CfdiFila>();
        private List<CfdiRow> _filas = new List<CfdiRow>();
        private bool _cargando = true;
        private bool _masivo;   // marcar todos: evita recalcular el resumen una vez por fila
        private static readonly CultureInfo Es = new CultureInfo("es-MX");

        private Window Ventana => Window.GetWindow(this);

        private sealed class MesItem
        {
            public string Texto; public DateTime? Desde; public DateTime? Hasta;
            public override string ToString() => Texto;
        }

        public PaginaCfdi(Sesion sesion)
        {
            InitializeComponent();
            _conn = sesion.Conn;
            _empresa = sesion.Empresa;
            ChkOcultarNominas.IsChecked = _empresa.OcultarNominas;
            BtnCrearDocumentos.Visibility = sesion.Perfil.ComercialPro ? Visibility.Visible : Visibility.Collapsed;   // solo con Comercial Pro

            CmbMes.Items.Add(new MesItem { Texto = "Todo el historial" });
            var hoy = DateTime.Today;
            for (int i = 0; i < 36; i++)
            {
                var m = new DateTime(hoy.Year, hoy.Month, 1).AddMonths(-i);
                string nombre = Es.DateTimeFormat.GetMonthName(m.Month) + " " + m.Year;
                CmbMes.Items.Add(new MesItem { Texto = char.ToUpper(nombre[0]) + nombre.Substring(1), Desde = m, Hasta = m.AddMonths(1).AddTicks(-1) });
            }
            CmbMes.SelectedIndex = 1;   // el mes en curso
            _cargando = false;
            Loaded += (s, e) => Cargar();
        }

        private static string TagSeleccionado(ComboBox combo) => (combo.SelectedItem as ComboBoxItem)?.Tag as string;

        private void BtnFiltros_Changed(object sender, RoutedEventArgs e) =>
            PanelFiltros.Visibility = BtnFiltros.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;

        private void CmbMes_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_cargando || !IsLoaded) return;
            // Elegir un mes reemplaza el rango libre de fechas.
            _cargando = true; DpDesde.SelectedDate = null; DpHasta.SelectedDate = null; _cargando = false;
            Cargar();
        }

        private void Fecha_SelectedDateChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_cargando || !IsLoaded) return;
            // Un rango libre de fechas manda sobre el mes.
            if (DpDesde.SelectedDate != null || DpHasta.SelectedDate != null) { _cargando = true; CmbMes.SelectedIndex = 0; _cargando = false; }
            Cargar();
        }

        private void Cargar()
        {
            if (_cargando || _conn.State != System.Data.ConnectionState.Open) return;
            string busqueda = string.IsNullOrWhiteSpace(TxtBuscar.Text) ? null : TxtBuscar.Text.Trim();
            string estatus = TagSeleccionado(CmbEstatus);
            string tipo = TagSeleccionado(CmbTipo);
            bool emitidos = TabEmitidos.IsChecked == true;
            var mes = CmbMes.SelectedItem as MesItem;
            DateTime? fechaDesde = DpDesde.SelectedDate ?? mes?.Desde;
            DateTime? fechaHasta = DpHasta.SelectedDate.HasValue ? DpHasta.SelectedDate.Value.Date.AddDays(1).AddTicks(-1) : mes?.Hasta;
            bool ocultarNominas = ChkOcultarNominas.IsChecked == true;

            _cfdis = BrosSatDb.ObtenerCfdiRecientes(_conn, _empresa.RFC, 50000,
                string.IsNullOrWhiteSpace(estatus) ? null : estatus,
                string.IsNullOrWhiteSpace(tipo) ? null : tipo, busqueda,
                ChkArchivados.IsChecked == true, emitidos ? "Emitidos" : "Recibidos",
                fechaDesde, fechaHasta, ocultarNominas);

            ColContraparte.Header = emitidos ? "Receptor" : "Emisor";
            _cargando = true; ChkTodos.IsChecked = false; _cargando = false;
            _filas = _cfdis.Select(c => ARow(c, emitidos)).ToList();
            foreach (var f in _filas) f.PropertyChanged += (s, e) => { if (!_masivo) ActualizarResumen(); };
            GridCfdi.ItemsSource = _filas;
            Vacio.Visibility = _cfdis.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            ActualizarResumen();
        }

        // «N seleccionados · N en el mes · total $X»; las acciones solo aparecen con algo marcado.
        private void ActualizarResumen()
        {
            int marcados = _filas.Count(f => f.Seleccionado);
            decimal total = _cfdis.Sum(c => c.Total ?? 0m);
            bool unMes = (CmbMes.SelectedItem as MesItem)?.Desde != null && DpDesde.SelectedDate == null && DpHasta.SelectedDate == null;
            LblResumen.Text = marcados.ToString("N0", Es) + (marcados == 1 ? " seleccionado" : " seleccionados") + " · " +
                              _cfdis.Count.ToString("N0", Es) + (_cfdis.Count == 50000 ? "+" : "") + (unMes ? " en el mes" : " en la lista") + " · total " + total.ToString("C2", Es);
            Acciones.Visibility = marcados > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private void ChkTodos_Changed(object sender, RoutedEventArgs e)
        {
            if (_cargando) return;
            bool marcar = ChkTodos.IsChecked == true;
            _masivo = true;
            foreach (var f in _filas) f.Seleccionado = marcar;
            _masivo = false;
            ActualizarResumen();
        }

        private static CfdiRow ARow(CfdiFila c, bool emitidos) => new CfdiRow
        {
            CfdiID = c.CfdiID, UUID = c.UUID.ToString(), RFCEmisor = c.RFCEmisor, NombreEmisor = c.NombreEmisor,
            RFCReceptor = c.RFCReceptor, Contraparte = emitidos ? c.RFCReceptor : c.RFCEmisor,
            NombreContraparte = emitidos ? c.RFCReceptor : (string.IsNullOrWhiteSpace(c.NombreEmisor) ? c.RFCEmisor : c.NombreEmisor),
            TipoComprobante = c.TipoComprobante,
            Serie = c.Serie,
            Folio = c.Folio,
            FechaEmision = c.FechaEmision.ToString("dd/MM/yyyy"),
            Subtotal = c.Subtotal.HasValue ? c.Subtotal.Value.ToString("C2", Es) : "-",
            Descuento = c.Descuento.HasValue ? c.Descuento.Value.ToString("C2", Es) : "-",
            IVA = c.IVA.HasValue ? c.IVA.Value.ToString("C2", Es) : "-",
            Retenciones = c.Retenciones.HasValue ? c.Retenciones.Value.ToString("C2", Es) : "-",
            Total = c.Total.HasValue ? c.Total.Value.ToString("C2", Es) : "-",
            Moneda = c.Moneda ?? "-", TipoCambio = c.TipoCambio?.ToString("N4", CultureInfo.InvariantCulture) ?? "-",
            FormaPago = c.FormaPago ?? "-", MetodoPago = c.MetodoPago ?? "-", EstatusSat = c.EstatusSat,
            RutaArchivoXml = c.RutaArchivoXml, Archivado = c.Archivado, FechaSincronizadoComercial = c.FechaSincronizadoComercial
        };

        private void Filtro_Changed(object sender, RoutedEventArgs e) { if (IsLoaded) Cargar(); }
        private void MenuDetalle_Click(object sender, RoutedEventArgs e) => AbrirDetalle();
        private void GridCfdi_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e) => AbrirDetalle();
        private void AbrirDetalle()
        {
            if (GridCfdi.SelectedItem is CfdiRow fila)
                new CfdiDetalleWindow(_conn, fila.CfdiID) { Owner = Ventana }.ShowDialog();
        }

        private void MenuArchivar_Click(object sender, RoutedEventArgs e)
        {
            if (!(GridCfdi.SelectedItem is CfdiRow fila))
            {
                MessageBox.Show(Ventana, "Selecciona un comprobante para archivarlo o mostrarlo de nuevo.", "BrosLMV Descargas", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            BrosSatDb.ArchivarCfdi(_conn, fila.CfdiID, !fila.Archivado);
            Cargar();
        }

        private void MenuCopiarUuid_Click(object sender, RoutedEventArgs e)
        {
            if (GridCfdi.SelectedItem is CfdiRow fila) Clipboard.SetText(fila.UUID ?? "");
        }

        private void BtnDescargarXml_Click(object sender, RoutedEventArgs e)
        {
            var seleccionados = _filas.Where(x => x.Seleccionado).ToList();
            if (seleccionados.Count == 0) return;
            new DescargarXmlWindow(seleccionados) { Owner = Ventana }.ShowDialog();
        }

        // Deja un pedido con los XML ya cargados en Comercial; el boton «Crear documentos desde XML»
        // de Comercial lo toma si no hay nada seleccionado en su lista (Comercial no se puede
        // manejar desde fuera, por eso el relevo es un archivo).
        private void BtnCrearDocumento_Click(object sender, RoutedEventArgs e)
        {
            if (TabRecibidos.IsChecked != true)
            {
                MessageBox.Show(Ventana, "Por ahora solo los comprobantes recibidos (compras y gastos) se convierten en documentos. Cambia a «Recibidos».", "BrosLMV Descargas", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            var marcados = _filas.Where(x => x.Seleccionado).ToList();
            if (marcados.Count == 0) return;
            if (string.IsNullOrWhiteSpace(_empresa.ComercialConexionSql))
            {
                MessageBox.Show(Ventana, "Esta empresa no tiene conexión a Comercial. Configúrala en Ajustes > Empresas (editar la empresa, paso «Conectar con CONTPAQi»).", "BrosLMV", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            var listos = new List<long>(); var yaConDoc = 0; var sinCargar = new List<string>();
            try
            {
                using (var comercial = new SqlConnection(DpapiHelper.DescifrarConexionSql(_empresa.ComercialConexionSql)))
                {
                    comercial.Open();
                    foreach (var c in marcados)
                    {
                        using (var cmd = new SqlCommand("SELECT TOP 1 DocSATID, ISNULL(DocumentID,0) FROM docDocumentCFDiSAT WHERE DeletedOn IS NULL AND UUID = @u AND Status <> 'Cancelado'", comercial))
                        {
                            cmd.Parameters.AddWithValue("@u", (c.UUID ?? "").ToUpperInvariant());
                            using (var r = cmd.ExecuteReader())
                            {
                                if (!r.Read()) { sinCargar.Add(c.UUID); continue; }
                                if (Convert.ToInt64(r[1]) > 0) { yaConDoc++; continue; }
                                listos.Add(Convert.ToInt64(r[0]));
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(Ventana, "No se pudo consultar Comercial:\n\n" + ex.Message, "BrosLMV", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            string resumen = $"Marcados: {marcados.Count}\n• Listos para crear documento: {listos.Count}\n• Ya tienen documento: {yaConDoc}\n• Aún no cargados en Comercial: {sinCargar.Count}";
            if (listos.Count == 0)
            {
                MessageBox.Show(Ventana, resumen + (sinCargar.Count > 0 ? "\n\nLos que faltan se cargan desde «Cargar a CONTPAQi»." : ""), "Crear documento", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            try
            {
                var carpeta = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "BrosLMV");
                Directory.CreateDirectory(carpeta);
                var ids = string.Join(",", listos);
                File.WriteAllText(Path.Combine(carpeta, "crear_doc_pedido.json"),
                    "{\"rfc\":\"" + _empresa.RFC + "\",\"fecha\":\"" + DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss") + "\",\"docSatIds\":[" + ids + "]}");
            }
            catch (Exception ex)
            {
                MessageBox.Show(Ventana, "No se pudo dejar el pedido:\n\n" + ex.Message, "BrosLMV", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            // Sin pasar por Comercial: el Runner abre la misma ventana de «Crear documentos desde XML» con estos XML.
            if (CreadorDocumentos.Disponible)
            {
                try
                {
                    int usuario = CreadorDocumentos.ElegirUsuario(Ventana, _empresa.RFC, _empresa.ComercialConexionSql);
                    if (usuario == 0) return;
                    CreadorDocumentos.Abrir(Ventana, _empresa.ComercialConexionSql, usuario, () => Cargar());
                    return;
                }
                catch (Exception ex)
                {
                    MessageBox.Show(Ventana, "No se pudo abrir la creación de documentos:\n\n" + ex.Message, "BrosLMV", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
            }
            MessageBox.Show(Ventana, resumen + "\n\nBrosLMV (el complemento de Comercial) no está instalado en este equipo, así que la ventana de creación no puede abrirse desde aquí. Instálalo, o en Comercial pulsa «Crear documentos desde XML» sin seleccionar nada: se abrirá con estos " + listos.Count + " XML.", "Pedido listo", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void BtnExportarExcel_Click(object sender, RoutedEventArgs e)
        {
            var ids = new HashSet<int>(_filas.Where(x => x.Seleccionado).Select(x => x.CfdiID));
            var elegidos = _cfdis.Where(c => ids.Contains(c.CfdiID)).ToList();
            if (elegidos.Count == 0) return;
            bool emitidos = TabEmitidos.IsChecked == true;
            var dialogo = new SaveFileDialog
            {
                Filter = "Libro de Excel (*.xlsx)|*.xlsx",
                FileName = $"CFDI_{(emitidos ? "Emitidos" : "Recibidos")}_{_empresa.RFC}_{DateTime.Now:yyyyMMdd_HHmm}.xlsx"
            };
            if (dialogo.ShowDialog(Ventana) != true) return;
            try
            {
                CrearExcel(dialogo.FileName, elegidos);
                var r = MessageBox.Show(Ventana,
                    $"Se creó el reporte de Excel con {elegidos.Count:N0} comprobantes:\n\n{dialogo.FileName}\n\n¿Deseas abrir el archivo ahora?",
                    "Exportación terminada",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Information);

                if (r == MessageBoxResult.Yes)
                {
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = dialogo.FileName,
                        UseShellExecute = true
                    });
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(Ventana, "No se pudo crear el archivo de Excel:\n\n" + ex.Message, "BrosLMV Descargas", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void CrearExcel(string ruta, List<CfdiFila> lista)
        {
            bool emitidos = TabEmitidos.IsChecked == true;
            using var libro = new XLWorkbook();
            var hoja = libro.Worksheets.Add("CFDI " + (emitidos ? "Emitidos" : "Recibidos"));
            hoja.ShowGridLines = true;

            // Encabezado corporativo
            hoja.Cell("A1").Value = "BrosLMV Descargas · Comprobantes " + (emitidos ? "Emitidos" : "Recibidos");
            hoja.Cell("A2").Value = _empresa.Nombre + "  ·  RFC: " + _empresa.RFC;
            hoja.Cell("A3").Value = "Generado: " + DateTime.Now.ToString("dd/MM/yyyy HH:mm") + "  ·  " + lista.Count.ToString("N0") + " registros filtrados";

            hoja.Range("A1:P1").Merge(); hoja.Range("A2:P2").Merge(); hoja.Range("A3:P3").Merge();
            hoja.Range("A1:P1").Style.Fill.BackgroundColor = XLColor.FromHtml("#15324F");
            hoja.Range("A1:P1").Style.Font.FontColor = XLColor.White;
            hoja.Range("A1:P1").Style.Font.Bold = true;
            hoja.Cell("A1").Style.Font.FontSize = 15;
            hoja.Row(1).Height = 30;

            hoja.Range("A2:P2").Style.Fill.BackgroundColor = XLColor.FromHtml("#24558A");
            hoja.Range("A2:P2").Style.Font.FontColor = XLColor.White;
            hoja.Range("A2:P2").Style.Font.Bold = true;
            hoja.Cell("A2").Style.Font.FontSize = 11;
            hoja.Row(2).Height = 22;

            hoja.Range("A3:P3").Style.Fill.BackgroundColor = XLColor.FromHtml("#F8FAFC");
            hoja.Range("A3:P3").Style.Font.FontColor = XLColor.FromHtml("#64748B");
            hoja.Range("A3:P3").Style.Font.Italic = true;
            hoja.Cell("A3").Style.Font.FontSize = 9.5;
            hoja.Row(3).Height = 20;

            string[] encabezados = { "UUID", "Serie", "Folio", "Contraparte", "RFC Contraparte", "Tipo", "Fecha Emisión", "Subtotal", "Descuento", "IVA", "Retenciones", "Total", "Moneda", "Forma Pago", "Método Pago", "Estatus SAT" };
            for (int i = 0; i < encabezados.Length; i++) hoja.Cell(5, i + 1).Value = encabezados[i];
            hoja.Row(5).Height = 24;

            for (int i = 0; i < lista.Count; i++)
            {
                var c = lista[i]; int f = i + 6;
                hoja.Cell(f, 1).Value = c.UUID.ToString();
                hoja.Cell(f, 2).Value = c.Serie ?? "";
                hoja.Cell(f, 3).Value = c.Folio ?? "";
                hoja.Cell(f, 4).Value = emitidos ? c.RFCReceptor : (c.NombreEmisor ?? c.RFCEmisor);
                hoja.Cell(f, 5).Value = emitidos ? c.RFCReceptor : c.RFCEmisor;
                hoja.Cell(f, 6).Value = c.TipoComprobante ?? "";
                hoja.Cell(f, 7).Value = c.FechaEmision;
                hoja.Cell(f, 8).Value = c.Subtotal ?? 0m;
                hoja.Cell(f, 9).Value = c.Descuento ?? 0m;
                hoja.Cell(f, 10).Value = c.IVA ?? 0m;
                hoja.Cell(f, 11).Value = c.Retenciones ?? 0m;
                hoja.Cell(f, 12).Value = c.Total ?? 0m;
                hoja.Cell(f, 13).Value = c.Moneda ?? "MXN";
                hoja.Cell(f, 14).Value = c.FormaPago ?? "";
                hoja.Cell(f, 15).Value = c.MetodoPago ?? "";
                hoja.Cell(f, 16).Value = c.EstatusSat ?? "";
            }

            var tabla = hoja.Range(5, 1, lista.Count + 5, encabezados.Length).CreateTable("CfdiListado");
            tabla.Theme = XLTableTheme.TableStyleMedium2;
            tabla.ShowTotalsRow = true;
            tabla.Field("Subtotal").TotalsRowFunction = XLTotalsRowFunction.Sum;
            tabla.Field("Descuento").TotalsRowFunction = XLTotalsRowFunction.Sum;
            tabla.Field("IVA").TotalsRowFunction = XLTotalsRowFunction.Sum;
            tabla.Field("Retenciones").TotalsRowFunction = XLTotalsRowFunction.Sum;
            tabla.Field("Total").TotalsRowFunction = XLTotalsRowFunction.Sum;

            hoja.Column(7).Style.DateFormat.Format = "yyyy-MM-dd HH:mm";
            hoja.Columns(8, 12).Style.NumberFormat.Format = "$#,##0.00;($#,##0.00);\"$0.00\"";
            hoja.SheetView.FreezeRows(5);
            hoja.SheetView.FreezeColumns(1);
            hoja.Columns().AdjustToContents();
            hoja.Column(1).Width = 38;
            hoja.Column(4).Width = Math.Min(42, Math.Max(24, hoja.Column(4).Width));
            hoja.Columns(8, 12).Width = 16;
            hoja.RangeUsed().Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            libro.SaveAs(ruta);
        }
    }
}
