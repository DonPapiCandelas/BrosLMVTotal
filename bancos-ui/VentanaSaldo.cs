// BrosLMV - Botones personalizados para CONTPAQi Comercial PRO
// Copyright (C) 2026 Cristofer Candelas Garcia
// GPL-3.0-or-later. Ver LICENSE en la raiz del repositorio.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using BrosLMV.Bancos.Carga;

namespace BrosLMV.BancosUI
{
    // Captura el saldo con que empieza una cuenta cuando no hay de donde sacarlo (el archivo no trae saldo y Comercial no tiene nada anterior).
    public class VentanaSaldoInicial : Window
    {
        private readonly DatePicker _fecha = new DatePicker { Width = 150, HorizontalAlignment = HorizontalAlignment.Left };
        private readonly TextBox _saldo = new TextBox { Width = 150, HorizontalAlignment = HorizontalAlignment.Left, HorizontalContentAlignment = HorizontalAlignment.Right };
        private readonly TextBlock _error = Tema.Txt("", 12, false, Tema.Pincel("#9A2A2A"), TextWrapping.Wrap);
        public bool Aceptado;
        public DateTime Fecha;
        public decimal Saldo;

        public VentanaSaldoInicial(Window dueno, string cuenta, DateTime fecha, decimal? sugerido)
        {
            Owner = dueno; Title = "Bancos — Saldo inicial"; Width = 440; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.CenterOwner; Background = Tema.Pagina;
            _fecha.SelectedDate = fecha.Date;
            if (sugerido.HasValue) _saldo.Text = sugerido.Value.ToString("#,##0.00", CultureInfo.InvariantCulture);
            var p = new StackPanel { Margin = new Thickness(20, 16, 20, 16) };
            p.Children.Add(Tema.Txt("Saldo inicial de la cuenta", 16, true));
            p.Children.Add(Tema.Txt(cuenta, 12, false, Tema.Texto2, TextWrapping.Wrap));
            p.Children.Add(new TextBlock
            {
                Margin = new Thickness(0, 8, 0, 10), TextWrapping = TextWrapping.Wrap, FontSize = 12, Foreground = Tema.Texto2,
                Text = "Escribe el saldo que tenía la cuenta al empezar ese día (antes de sus movimientos). Con él se calcula el saldo corrido del estado de cuenta; el saldo del banco, si el archivo lo trae, se conserva aparte."
            });
            p.Children.Add(Tema.Txt("Fecha (el saldo es al empezar ese día)", 12, false, Tema.Texto2)); p.Children.Add(_fecha);
            var l2 = Tema.Txt("Saldo", 12, false, Tema.Texto2); l2.Margin = new Thickness(0, 10, 0, 0); p.Children.Add(l2); p.Children.Add(_saldo);
            _error.Margin = new Thickness(0, 8, 0, 0); p.Children.Add(_error);
            var pie = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
            var cancelar = Tema.Boton("Cancelar", (s, e) => Close()); cancelar.Margin = new Thickness(0, 0, 8, 0);
            pie.Children.Add(cancelar);
            pie.Children.Add(Tema.Boton("Guardar", (s, e) => Guardar(), true));
            p.Children.Add(pie);
            Content = p;
        }

        // Acepta «1,234.56», «1234.56» y «1.234,56».
        public static bool LeerImporte(string texto, out decimal valor)
        {
            valor = 0m; texto = (texto ?? "").Trim().Replace("$", "").Replace(" ", "");
            if (texto.Length == 0) return false;
            int coma = texto.LastIndexOf(','), punto = texto.LastIndexOf('.');
            if (coma > punto) texto = texto.Replace(".", "").Replace(',', '.'); else texto = texto.Replace(",", "");
            return decimal.TryParse(texto, NumberStyles.Number | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out valor);
        }

        private void Guardar()
        {
            decimal v;
            if (!_fecha.SelectedDate.HasValue) { _error.Text = "Elige la fecha."; return; }
            if (!LeerImporte(_saldo.Text, out v)) { _error.Text = "Escribe el saldo como número (por ejemplo 12,345.67)."; return; }
            Fecha = _fecha.SelectedDate.Value.Date; Saldo = Math.Round(v, 2); Aceptado = true; Close();
        }
    }

    // «Recalcular saldo…»: elige cuenta y fecha, muestra lo que cambiaria y, si se confirma, lo aplica con un lote propio (que se puede deshacer).
    public class VentanaRecalcular : Window
    {
        private readonly Contexto _ctx;
        private readonly ComboBox _cuenta = new ComboBox { MinWidth = 340 };
        private readonly DatePicker _desde = new DatePicker { Width = 150, Margin = new Thickness(8, 0, 0, 0) };
        private readonly TextBlock _texto = Tema.Txt("", 12, false, Tema.Texto, TextWrapping.Wrap);
        private readonly TextBlock _estado = Tema.Txt("", 12, false, Tema.Texto2, TextWrapping.Wrap);
        private Button _btnVer, _btnAplicar, _btnDeshacer;
        private long _cuentaVista; private DateTime _desdeVista; private bool _hayVista;
        public bool Cambio;       // se aplico o se deshizo un recalculo: quien abrio la ventana debe releer

        public VentanaRecalcular(Contexto ctx, Window dueno, List<CuentaBanco> cuentas)
        {
            _ctx = ctx; Owner = dueno;
            Title = "Bancos — Recalcular saldo"; Width = 760; Height = 520; MinWidth = 620; MinHeight = 420;
            WindowStartupLocation = WindowStartupLocation.CenterOwner; Background = Tema.Pagina;
            _cuenta.ItemsSource = cuentas; if (cuentas.Count > 0) _cuenta.SelectedIndex = 0;
            _desde.SelectedDate = DateTime.Today.AddDays(-30);
            _cuenta.SelectionChanged += (s, e) => Invalidar(); _desde.SelectedDateChanged += (s, e) => Invalidar();

            var raiz = new DockPanel { Margin = new Thickness(20, 16, 20, 16), LastChildFill = true };
            var cab = new StackPanel();
            cab.Children.Add(Tema.Txt("Recalcular el saldo del estado de cuenta", 16, true));
            cab.Children.Add(new TextBlock
            {
                Margin = new Thickness(0, 4, 0, 10), TextWrapping = TextWrapping.Wrap, FontSize = 12, Foreground = Tema.Texto2,
                Text = "Comercial muestra el saldo que está guardado en cada renglón. Aquí se vuelve a calcular en orden (saldo anterior + abonos − cargos) desde la fecha que elijas, " +
                       "incluidos los renglones que no cargó Bancos. El saldo que dio el banco no se modifica. Primero verás lo que cambiaría; después puedes aplicarlo y, si hace falta, deshacerlo."
            });
            var fila = new StackPanel { Orientation = Orientation.Horizontal };
            fila.Children.Add(Tema.Txt("Cuenta", 13)); var cm = _cuenta; cm.Margin = new Thickness(8, 0, 0, 0); fila.Children.Add(cm);
            var l = Tema.Txt("desde", 13); l.Margin = new Thickness(12, 0, 0, 0); fila.Children.Add(l); fila.Children.Add(_desde);
            _btnVer = Tema.Boton("Ver qué cambiaría", async (s, e) => await Ver()); _btnVer.Margin = new Thickness(12, 0, 0, 0); fila.Children.Add(_btnVer);
            cab.Children.Add(fila);
            DockPanel.SetDock(cab, Dock.Top); raiz.Children.Add(cab);

            var pie = new DockPanel { Margin = new Thickness(0, 12, 0, 0), LastChildFill = true };
            var cerrar = Tema.Boton("Cerrar", (s, e) => Close()); DockPanel.SetDock(cerrar, Dock.Right); pie.Children.Add(cerrar);
            _btnAplicar = Tema.Boton("Aplicar recálculo", async (s, e) => await Aplicar(), true); _btnAplicar.IsEnabled = false; _btnAplicar.Margin = new Thickness(0, 0, 8, 0); DockPanel.SetDock(_btnAplicar, Dock.Right); pie.Children.Add(_btnAplicar);
            _btnDeshacer = Tema.Boton("Deshacer último recálculo", async (s, e) => await Deshacer()); _btnDeshacer.Margin = new Thickness(0, 0, 8, 0); DockPanel.SetDock(_btnDeshacer, Dock.Right); pie.Children.Add(_btnDeshacer);
            pie.Children.Add(_estado);
            DockPanel.SetDock(pie, Dock.Bottom); raiz.Children.Add(pie);

            var caja = new Border { Margin = new Thickness(0, 12, 0, 0), Background = Tema.Superficie, BorderBrush = Tema.Linea, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Padding = new Thickness(14, 10, 14, 10),
                Child = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = _texto } };
            raiz.Children.Add(caja);
            Content = raiz;
        }

        public void PrevisualizarParaFoto(DateTime desde) { _desde.SelectedDate = desde; var _ = Ver(); }

        private void Invalidar() { _hayVista = false; if (_btnAplicar != null) _btnAplicar.IsEnabled = false; }

        private static string Texto(ResultadoSaldo r, bool aplicado)
        {
            var ci = new CultureInfo("es-MX");
            var l = new List<string>();
            l.Add(r.Resumen + ".");
            l.Add("Se recorrieron " + r.Renglones.ToString("#,##0") + " renglones desde el " + r.Desde.ToString("dd/MM/yyyy") + "; " + (aplicado ? "se actualizó el saldo de " : "cambiaría el saldo de ") + r.Ajustados.ToString("#,##0") + ".");
            if (r.SinSaldoInicial) l.Add("Sin saldo inicial: no hay un saldo anterior en Comercial, ni el archivo lo trae, ni se ha capturado. El cálculo empieza en cero; captura el saldo inicial al cargar un archivo para que sea correcto.");
            if (r.Diferencias > 0) l.Add(r.TextoDiferencias); else if (r.Renglones > 0) l.Add("Todos los renglones que traen saldo del banco coinciden con el calculado.");
            return string.Join("\n\n", l);
        }

        private async Task Ver()
        {
            var c = _cuenta.SelectedItem as CuentaBanco;
            if (c == null || !_desde.SelectedDate.HasValue) { _estado.Text = "Elige la cuenta y la fecha."; return; }
            long id = c.Id; var desde = _desde.SelectedDate.Value.Date;
            _estado.Text = "Calculando…"; _btnVer.IsEnabled = false;
            try
            {
                var r = await Task.Run(() => _ctx.Banco.PrevisualizarRecalculo(id, desde));
                _texto.Text = Texto(r, false); _estado.Text = "";
                _cuentaVista = id; _desdeVista = desde; _hayVista = true; _btnAplicar.IsEnabled = r.Ajustados > 0;
                if (r.Ajustados == 0) _estado.Text = "No hay nada que cambiar.";
            }
            catch (Exception ex) { _estado.Text = "No se pudo calcular: " + ex.Message; }
            _btnVer.IsEnabled = true;
        }

        private async Task Aplicar()
        {
            if (!_hayVista) return;
            if (MessageBox.Show(this, "Se actualizará el saldo de los renglones que cambian. Podrás deshacerlo con «Deshacer último recálculo».\n\n¿Continuar?", "Bancos", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            long id = _cuentaVista; var desde = _desdeVista; _btnAplicar.IsEnabled = false;
            try
            {
                var r = await Task.Run(() => _ctx.Banco.RecalcularSaldo(id, desde));
                _texto.Text = Texto(r, true); _estado.Text = "Listo."; Cambio = true; _hayVista = false;
            }
            catch (Exception ex) { _estado.Text = "No se pudo recalcular: " + ex.Message; }
        }

        private async Task Deshacer()
        {
            if (MessageBox.Show(this, "¿Deshacer tu último recálculo de saldo?", "Bancos", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            try { _estado.Text = await Task.Run(() => _ctx.Banco.DeshacerRecalculo()); Cambio = true; _hayVista = false; _btnAplicar.IsEnabled = false; }
            catch (Exception ex) { _estado.Text = "No se pudo deshacer: " + ex.Message; }
        }
    }
}
