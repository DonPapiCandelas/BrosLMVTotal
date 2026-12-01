// BrosLMV - Botones personalizados para CONTPAQi Comercial PRO
// Copyright (C) 2026 Cristofer Candelas Garcia
// GPL-3.0-or-later. Ver LICENSE en la raiz del repositorio.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using BrosLMV.Bancos.Carga;
using BrosLMV.Bancos.Layouts;
using BrosLMV.Bancos.Motor;

namespace BrosLMV.BancosUI
{
    // La bandeja: los archivos que llegan (carpeta vigilada, arrastrar o elegir), con su estado, y la carga al estado de cuenta de Comercial.
    public class PaginaBandeja : UserControl
    {
        private readonly Contexto _ctx;
        private readonly VentanaPrincipal _dueno;
        private List<CuentaBanco> _cuentas = new List<CuentaBanco>();
        private List<Layout> _layouts = Catalogo.Combinar(null);
        private readonly System.Threading.Tasks.TaskCompletionSource<bool> _iniciado = new System.Threading.Tasks.TaskCompletionSource<bool>();
        private readonly List<AnalisisArchivo> _items = new List<AnalisisArchivo>();
        private readonly HashSet<string> _enAnalisis = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private AnalisisArchivo _sel;
        private string _carpeta = "";
        private FileSystemWatcher _vigilante;
        private readonly DispatcherTimer _debounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1500) };
        private string _mensaje = "";

        private readonly Grid _raiz = new Grid();
        private readonly StackPanel _lista = new StackPanel();
        private readonly ContentControl _detalle = new ContentControl();
        private readonly TextBlock _resumen = Tema.Txt("", 12, false, Tema.Texto2);
        private readonly TextBlock _carpetaTxt = Tema.Txt("", 12, false, Tema.Texto2);
        private Button _btnCargar;

        public PaginaBandeja(Contexto ctx, VentanaPrincipal dueno)
        {
            _ctx = ctx; _dueno = dueno;
            Content = _raiz;
            AllowDrop = true;
            Drop += (s, e) => { var f = e.Data.GetData(DataFormats.FileDrop) as string[]; if (f != null) AgregarArchivos(f); };
            _debounce.Tick += (s, e) => { _debounce.Stop(); Escanear(); };
            Construir();
        }

        // ---------- estructura ----------
        private void Construir()
        {
            _raiz.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _raiz.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });      // la lista toma el alto de su contenido (con tope y scroll)
            _raiz.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star), MinHeight = 300 });   // el detalle es el que crece con la ventana
            _raiz.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var barra = new DockPanel { Margin = new Thickness(20, 14, 20, 10), LastChildFill = true };
            var agregar = Tema.Boton("Agregar archivos", (s, e) => ElegirArchivos());
            DockPanel.SetDock(agregar, Dock.Right); barra.Children.Add(agregar);
            var cambiar = Tema.Boton("Carpeta…", (s, e) => ElegirCarpeta(), false, true);
            DockPanel.SetDock(cambiar, Dock.Right); barra.Children.Add(cambiar);
            barra.Children.Add(_carpetaTxt);
            Grid.SetRow(barra, 0); _raiz.Children.Add(barra);

            var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = _lista, Margin = new Thickness(20, 0, 20, 0), MaxHeight = 170 };
            var caja = new Border { Background = Tema.Superficie, BorderBrush = Tema.Linea, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Child = scroll, Margin = new Thickness(20, 0, 20, 0) };
            scroll.Margin = new Thickness(0);
            Grid.SetRow(caja, 1); _raiz.Children.Add(caja);

            var cajaDet = new Border { Background = Tema.Superficie, BorderBrush = Tema.Linea, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Margin = new Thickness(20, 12, 20, 0), Child = _detalle };
            Grid.SetRow(cajaDet, 2); _raiz.Children.Add(cajaDet);

            var pie = new DockPanel { Margin = new Thickness(20, 12, 20, 14), LastChildFill = true };
            _btnCargar = Tema.Boton("Cargar", (s, e) => CargarListos(), true);
            DockPanel.SetDock(_btnCargar, Dock.Right); pie.Children.Add(_btnCargar);
            var mas = Tema.Boton("Más ▾", null);
            mas.Click += (s, e) => MenuMas(mas);
            mas.Margin = new Thickness(0, 0, 12, 0);
            DockPanel.SetDock(mas, Dock.Left); pie.Children.Add(mas);
            _resumen.TextWrapping = TextWrapping.Wrap; _resumen.TextTrimming = TextTrimming.None;      // el resumen de saldos de una carga puede ser largo
            _resumen.Margin = new Thickness(0, 0, 12, 0);
            pie.Children.Add(_resumen);
            Grid.SetRow(pie, 3); _raiz.Children.Add(pie);
        }

        // ---------- arranque ----------
        public async Task IniciarAsync()
        {
            await RecargarCuentasAsync();
            try
            {
                await Task.Run(() =>
                {
                    _layouts = Catalogo.Combinar(_ctx.Banco.LayoutsEmpresa());
                    _carpeta = _ctx.Banco.Config("carpeta", "");
                });
            }
            catch (Exception ex) { _mensaje = "No se pudo leer la empresa: " + ex.Message; }
            _iniciado.TrySetResult(true);
            await AvisarSiHayRepetidos();
            PonerCarpeta(_carpeta, false);
            Pintar();
            Escanear();
        }

        private void AgregarAviso(string texto) { _mensaje = (string.IsNullOrEmpty(_mensaje) ? "" : _mensaje + " · ") + texto; }

        // Lee las cuentas de la empresa. Si falla o no hay ninguna, lo dice en la franja (antes la lista quedaba vacia sin explicacion).
        private async Task RecargarCuentasAsync()
        {
            try
            {
                var lista = await Task.Run(() => _ctx.Banco.Cuentas());
                _cuentas = lista;
                if (lista.Count == 0) AgregarAviso("No hay cuentas de la empresa en Cuentas bancarias y tarjetas de Comercial.");
            }
            catch (Exception ex) { AgregarAviso("No pude leer las cuentas bancarias de Comercial: " + ex.Message); }
        }

        public void RecargarLayouts()
        {
            Task.Run(() => _ctx.Banco.LayoutsEmpresa()).ContinueWith(t =>
            {
                if (t.IsFaulted) return;
                Dispatcher.Invoke(() => { _layouts = Catalogo.Combinar(t.Result); foreach (var a in _items.ToList()) Reanalizar(a); });
            });
        }

        public List<Layout> Layouts { get { return _layouts; } }
        public List<CuentaBanco> Cuentas { get { return _cuentas; } }
        public AnalisisArchivo Seleccionado { get { return _sel; } }
        public IEnumerable<AnalisisArchivo> Archivos { get { return _items.ToList(); } }

        // ---------- carpeta vigilada ----------
        private void PonerCarpeta(string carpeta, bool guardar)
        {
            _carpeta = carpeta ?? "";
            _carpetaTxt.Text = _carpeta.Length == 0 ? "Elige la carpeta donde llegan los archivos del banco" : _carpeta;
            if (_vigilante != null) { _vigilante.Dispose(); _vigilante = null; }
            if (_carpeta.Length > 0 && Directory.Exists(_carpeta))
            {
                try
                {
                    _vigilante = new FileSystemWatcher(_carpeta) { IncludeSubdirectories = false, EnableRaisingEvents = true, NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size };
                    FileSystemEventHandler h = (s, e) => Dispatcher.BeginInvoke(new Action(() => { _debounce.Stop(); _debounce.Start(); }));
                    _vigilante.Created += h; _vigilante.Changed += h; _vigilante.Deleted += h; _vigilante.Renamed += (s, e) => h(s, e);
                }
                catch { }
            }
            if (guardar) { var c = _carpeta; Task.Run(() => _ctx.Banco.PonerConfig("carpeta", c)); }
        }

        private void ElegirCarpeta()
        {
            var d = new Microsoft.Win32.OpenFolderDialog { Title = "Carpeta donde llegan los archivos del banco" };
            if (_carpeta.Length > 0 && Directory.Exists(_carpeta)) d.InitialDirectory = _carpeta;
            if (d.ShowDialog(_dueno) == true) { PonerCarpeta(d.FolderName, true); Escanear(); }
        }

        private void ElegirArchivos()
        {
            var d = new Microsoft.Win32.OpenFileDialog { Multiselect = true, Title = "Archivos del banco", Filter = "Estados de cuenta y movimientos|*.csv;*.txt;*.xlsx;*.xlsm;*.xls;*.pdf|Todos|*.*" };
            if (d.ShowDialog(_dueno) == true) AgregarArchivos(d.FileNames);
        }

        private void Escanear()
        {
            if (_carpeta.Length == 0 || !Directory.Exists(_carpeta)) return;
            string[] archivos;
            try { archivos = Directory.GetFiles(_carpeta).Where(Lector.EsArchivoDeBanco).ToArray(); } catch { return; }
            // lo que ya no esta en la carpeta sale de la lista (si venia de ella)
            foreach (var a in _items.Where(x => EnCarpeta(x.Ruta) && !File.Exists(x.Ruta)).ToList()) { _items.Remove(a); if (_sel == a) _sel = null; }
            AgregarArchivos(archivos);
            Pintar();
        }

        private bool EnCarpeta(string ruta)
        {
            try { return _carpeta.Length > 0 && string.Equals(Path.GetDirectoryName(Path.GetFullPath(ruta)), Path.GetFullPath(_carpeta).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase); } catch { return false; }
        }

        // ---------- analisis ----------
        public void AgregarArchivos(IEnumerable<string> rutas)
        {
            foreach (var r in rutas.Where(x => File.Exists(x) && Lector.EsArchivoDeBanco(x)))
            {
                if (_items.Any(i => string.Equals(i.Ruta, r, StringComparison.OrdinalIgnoreCase)) || !_enAnalisis.Add(r)) continue;
                string ruta = r;
                _items.Add(new AnalisisArchivo { Ruta = ruta, Nombre = Path.GetFileName(ruta), Estado = EstadoArchivo.Revisar, Chip = "Leyendo…" });
                Task.Run(() => { _iniciado.Task.Wait(); EsperarArchivo(ruta); return Analizador.Analizar(ruta, _layouts, _cuentas, (c, d, h) => _ctx.Banco.Existentes(c, d, h), (c, f) => _ctx.Banco.SaldoAnterior(c, f), h => _ctx.Banco.ArchivoYaCargado(h), (c, f) => _ctx.Banco.SaldosIniciales(c, f)); }).ContinueWith(t =>
                    Dispatcher.Invoke(() =>
                    {
                        _enAnalisis.Remove(ruta);
                        var viejo = _items.FirstOrDefault(i => string.Equals(i.Ruta, ruta, StringComparison.OrdinalIgnoreCase));
                        int pos = viejo == null ? -1 : _items.IndexOf(viejo);
                        var nuevo = t.IsFaulted ? new AnalisisArchivo { Ruta = ruta, Nombre = Path.GetFileName(ruta), Estado = EstadoArchivo.Error, Chip = "No se pudo leer", Mensaje = t.Exception.GetBaseException().Message } : t.Result;
                        if (pos >= 0) _items[pos] = nuevo; else _items.Add(nuevo);
                        if (_sel == viejo) _sel = nuevo;
                        if (_sel == null) _sel = nuevo;
                        Pintar();
                    }));
            }
            Pintar();
        }

        private static void EsperarArchivo(string ruta)
        {
            // un archivo que se esta copiando todavia no se puede abrir
            for (int i = 0; i < 12; i++)
            {
                try { using (File.Open(ruta, FileMode.Open, FileAccess.Read, FileShare.Read)) return; } catch (IOException) { System.Threading.Thread.Sleep(500); }
            }
        }

        private void Reanalizar(AnalisisArchivo a)
        {
            string ruta = a.Ruta;
            _items.Remove(a); if (_sel == a) _sel = null;
            AgregarArchivos(new[] { ruta });
        }

        // ---------- pintar ----------
        private void Pintar()
        {
            _lista.Children.Clear();
            if (_items.Count == 0)
            {
                _lista.Children.Add(new StackPanel
                {
                    Margin = new Thickness(0, 46, 0, 46), HorizontalAlignment = HorizontalAlignment.Center,
                    Children = { Tema.Txt(_carpeta.Length == 0 ? "Elige una carpeta para empezar" : "Sin archivos por cargar", 15, true, Tema.Texto), Tema.Txt("Suelta aquí los archivos del banco", 12, false, Tema.Texto2) }
                });
            }
            foreach (var a in _items) _lista.Children.Add(Fila(a));
            _detalle.Content = _sel == null ? null : Detalle(_sel);
            int listos = _items.Count(i => i.Estado == EstadoArchivo.Listo);
            int movs = _items.Where(i => i.Estado == EstadoArchivo.Listo).Sum(i => i.TotalNuevos);
            int revisar = _items.Count(i => i.Estado == EstadoArchivo.Revisar && i.Chip != "Leyendo…");
            int noCuadran = _items.Count(i => i.Estado == EstadoArchivo.NoCuadra);
            int sinVerificar = _items.Count(i => i.Estado == EstadoArchivo.SinVerificar);
            int sin = _items.Count(i => i.Estado == EstadoArchivo.SinLayout || i.Estado == EstadoArchivo.Error);
            var partes = new List<string>();
            if (_mensaje.Length > 0) partes.Add(_mensaje);
            else
            {
                if (_sel != null && _sel.Grupos.Count > 0)
                {
                    int nu = _sel.TotalNuevos, rep = _sel.TotalRepetidos;
                    partes.Add(nu + (nu == 1 ? " nuevo" : " nuevos"));
                    if (rep > 0) partes.Add(rep + (rep == 1 ? " ya cargado" : " ya cargados"));
                }
                if (_items.Count > 1)
                {
                    var otros = new List<string>();
                    otros.Add(listos + (listos == 1 ? " listo" : " listos"));
                    if (revisar > 0) otros.Add(revisar + " por revisar");
                    if (noCuadran > 0) otros.Add(noCuadran + (noCuadran == 1 ? " no cuadra (no se carga)" : " no cuadran (no se cargan)"));
                    if (sinVerificar > 0) otros.Add(sinVerificar + (sinVerificar == 1 ? " sin verificar (no se carga)" : " sin verificar (no se cargan)"));
                    if (sin > 0) otros.Add(sin + " sin layout o con error");
                    partes.Add("Bandeja: " + string.Join(", ", otros));
                }
            }
            _resumen.Text = string.Join(" · ", partes);
            _btnCargar.Content = listos > 0 ? "Cargar " + movs.ToString("#,##0") + (movs == 1 ? " movimiento" : " movimientos") + (listos > 1 ? " (" + listos + " archivos)" : "") : "Cargar";
            _btnCargar.IsEnabled = listos > 0;
        }

        private UIElement Fila(AnalisisArchivo a)
        {
            var g = new Grid { Margin = new Thickness(0), Cursor = Cursors.Hand };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var av = Tema.Avatar(a.Banco); av.Margin = new Thickness(0, 0, 12, 0); g.Children.Add(av);
            var meta = new List<string>();
            if (a.Banco.Length > 0) meta.Add(a.Banco);
            var cta = a.Grupos.Count == 1 && a.Grupos[0].Cuenta != null ? a.Grupos[0].Cuenta.Nombre : (a.Grupos.Count > 1 ? a.Grupos.Count + " cuentas" : "");
            if (cta.Length > 0) meta.Add(cta);
            if (a.Periodo.Length > 0) meta.Add(a.Periodo);
            if (a.TotalMovs > 0) meta.Add(a.TotalMovs.ToString("#,##0") + " mov.");
            if (meta.Count == 0 && a.Mensaje.Length > 0) meta.Add(a.Mensaje);
            var texto = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            texto.Children.Add(Tema.Txt(a.Nombre, 13, false));
            texto.Children.Add(Tema.Txt(string.Join(" · ", meta), 12, false, Tema.Texto2));
            Grid.SetColumn(texto, 1); g.Children.Add(texto);
            var ver = a.Veredicto; var chip = Tema.Chip(ver.Chip, TonoDe(ver.Nivel)); Grid.SetColumn(chip, 2); g.Children.Add(chip);
            var fila = new Border { Padding = new Thickness(16, 10, 16, 10), BorderBrush = Tema.Linea, BorderThickness = new Thickness(0, 0, 0, 1), Background = a == _sel ? Tema.AcentoFondo : Brushes.Transparent, Child = g };
            fila.MouseEnter += (s, e) => { if (a != _sel) fila.Background = Tema.Hover; };
            fila.MouseLeave += (s, e) => { if (a != _sel) fila.Background = Brushes.Transparent; };
            fila.MouseLeftButtonUp += (s, e) => { if (_sel != a) _verComprobacion = false; _sel = a; Pintar(); };
            return fila;
        }

        private sealed class FilaVista
        {
            public string Fecha { get; set; } public string Hora { get; set; } public string Descripcion { get; set; } public string Cargo { get; set; } public string Abono { get; set; } public string Saldo { get; set; } public string Tipo { get; set; } public bool YaCargado { get; set; }
        }

        private bool _verComprobacion;      // el plegable «Ver comprobación» del archivo seleccionado

        private static Tono TonoDe(NivelVeredicto n)
        {
            switch (n) { case NivelVeredicto.Verde: return Tono.Bueno; case NivelVeredicto.Ambar: return Tono.Aviso; case NivelVeredicto.Rojo: return Tono.Malo; default: return Tono.Neutro; }
        }

        private static string Peso(decimal d) { return (d < 0 ? "-" : "") + "$" + Tema.Dinero(Math.Abs(d)); }

        private void Releer(AnalisisArchivo a)
        {
            Analizador.Reevaluar(a, (cc, d, h) => _ctx.Banco.Existentes(cc, d, h), (cc, ff) => _ctx.Banco.SaldoAnterior(cc, ff), hh => _ctx.Banco.ArchivoYaCargado(hh), (cc, ff) => _ctx.Banco.SaldosIniciales(cc, ff));
        }

        private UIElement Detalle(AnalisisArchivo a)
        {
            var v = a.Veredicto;
            var panel = new Grid();
            panel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });                                  // encabezado
            panel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });                                  // veredicto (+ comprobacion si se despliega)
            panel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });                                  // cifras
            panel.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star), MinHeight = 120 });   // la tabla toma lo que sobra
            var enc = Encabezado(a); Grid.SetRow(enc, 0); panel.Children.Add(enc);
            var fr = Franja(a, v); Grid.SetRow(fr, 1); panel.Children.Add(fr);
            var cif = Cifras(a); Grid.SetRow(cif, 2); panel.Children.Add(cif);
            var tabla = Tabla(a); Grid.SetRow(tabla, 3); panel.Children.Add(tabla);
            return panel;
        }

        // 1) archivo a la izquierda, a que cuenta se carga a la derecha
        private UIElement Encabezado(AnalisisArchivo a)
        {
            var g = new Grid { Margin = new Thickness(16, 12, 16, 10) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            bool tarjeta = EsTarjeta(a);
            var sub = new List<string>();
            sub.Add((tarjeta ? "Tarjeta" : "Cuenta") + (a.Banco.Length > 0 ? " " + a.Banco : ""));
            if (a.Periodo.Length > 0) sub.Add(a.Periodo);
            if (a.Comprobante != null && a.Comprobante.PaginasTotal > 0) sub.Add(a.Comprobante.PaginasTotal + (a.Comprobante.PaginasTotal == 1 ? " página" : " páginas"));
            var av = Tema.Avatar(a.Banco); av.Margin = new Thickness(0, 0, 12, 0);
            var textos = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var nombre = Tema.Txt(a.Nombre, 14, true); nombre.ToolTip = a.Ruta; textos.Children.Add(nombre);
            textos.Children.Add(Tema.Txt(string.Join(" · ", sub), 12, false, Tema.Texto2));
            var izq = new DockPanel { LastChildFill = true, Margin = new Thickness(0, 0, 16, 0) };
            DockPanel.SetDock(av, Dock.Left); izq.Children.Add(av); izq.Children.Add(textos);
            Grid.SetColumn(izq, 0); g.Children.Add(izq);

            var der = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            foreach (var gr in a.Grupos)
            {
                var gg = gr;
                var fila = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, der.Children.Count > 0 ? 6 : 0, 0, 0), HorizontalAlignment = HorizontalAlignment.Right };
                string etiqueta = a.Grupos.Count > 1 ? (gr.CuentaArchivo.Length > 0 ? gr.CuentaArchivo : "Sin cuenta") + " · " + gr.Movs.Count + " mov. → " : "Cargar en";
                var lbl = Tema.Txt(etiqueta, 12, false, Tema.Texto2); lbl.Margin = new Thickness(0, 0, 8, 0); fila.Children.Add(lbl);
                var combo = new ComboBox { MinWidth = 240, MaxWidth = 380, ItemsSource = _cuentas, SelectedItem = gr.Cuenta };
                combo.SelectionChanged += (s, e) =>
                {
                    var c = combo.SelectedItem as CuentaBanco;
                    if (c == null || c == gg.Cuenta && gg.Confirmada) return;
                    Analizador.Asignar(a, gg, c, (cc, d, h) => _ctx.Banco.Existentes(cc, d, h), (cc, ff) => _ctx.Banco.SaldoAnterior(cc, ff), hh => _ctx.Banco.ArchivoYaCargado(hh), (cc, ff) => _ctx.Banco.SaldosIniciales(cc, ff));
                    Pintar();
                };
                fila.Children.Add(combo);
                der.Children.Add(fila);
            }
            Grid.SetColumn(der, 1); g.Children.Add(der);
            return g;
        }

        // 2) la franja unica: una frase que dice que hacer, con el color del estado
        private UIElement Franja(AnalisisArchivo a, VeredictoArchivo v)
        {
            Brush fondo, texto; Tema.Colores(TonoDe(v.Nivel), out fondo, out texto);
            var cont = new StackPanel { Margin = new Thickness(16, 0, 16, 10) };
            var caja = new StackPanel();
            var borde = new Border { Background = fondo, CornerRadius = new CornerRadius(8), Padding = new Thickness(12, 8, 12, 8), Child = caja };
            cont.Children.Add(borde);

            var fila = new Grid();
            fila.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            fila.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var frase = new TextBlock { Text = v.Frase, FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = texto, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
            Grid.SetColumn(frase, 0); fila.Children.Add(frase);
            var enlaces = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            if (a.Estado == EstadoArchivo.SinLayout || a.Estado == EstadoArchivo.Error)
                enlaces.Children.Add(Tema.Boton("Abrir en Layouts", (s, e) => _dueno.AbrirEditor(a), false, true));
            if (a.Comprobante != null || a.Layout != null)
                enlaces.Children.Add(Tema.Boton(_verComprobacion ? "Ocultar comprobación ▴" : "Ver comprobación ▾", (s, e) => { _verComprobacion = !_verComprobacion; Pintar(); }, false, true));
            Grid.SetColumn(enlaces, 1); fila.Children.Add(enlaces);
            caja.Children.Add(fila);

            // lo que se puede hacer ahi mismo: nunca queda bloqueado sin saber por que
            UIElement accion = null;
            switch (v.Accion)
            {
                case AccionVeredicto.ConfirmarCuenta:
                    accion = Tema.Boton("Confirmar cuenta", (s, e) => { foreach (var g in a.Grupos) if (g.Cuenta != null) g.Confirmada = true; Releer(a); Pintar(); });
                    break;
                case AccionVeredicto.CargarAsi:
                    accion = Tema.Boton("Cargar así", (s, e) => { foreach (var g in a.Grupos) g.ContinuidadConfirmada = true; Releer(a); Pintar(); });
                    break;
                case AccionVeredicto.CasillaCargarSinComprobar:
                case AccionVeredicto.CasillaCargarAunqueNoCuadre:
                case AccionVeredicto.CasillaCuentaCorrecta:
                    {
                        string t = v.Accion == AccionVeredicto.CasillaCargarSinComprobar ? "Cargar sin comprobar" : v.Accion == AccionVeredicto.CasillaCargarAunqueNoCuadre ? "Cargar aunque no cuadre" : "Sí, es la cuenta correcta";
                        var cb = new CheckBox { Content = t, IsChecked = v.Marcada, Foreground = texto, FontSize = 12, FontWeight = FontWeights.SemiBold };
                        if (a.Comprobante != null && a.Comprobante.Motivos.Count > 0) cb.ToolTip = string.Join(" ", a.Comprobante.Motivos);
                        var accionActual = v.Accion;
                        cb.Click += (s, e) =>
                        {
                            bool on = cb.IsChecked == true;
                            if (accionActual == AccionVeredicto.CasillaCuentaCorrecta) a.BancoDistintoConfirmado = on; else a.CargarSinComprobar = on;
                            Releer(a); Pintar();
                        };
                        accion = cb;
                    }
                    break;
            }
            if (accion != null) { ((FrameworkElement)accion).Margin = new Thickness(0, 6, 0, 0); ((FrameworkElement)accion).HorizontalAlignment = HorizontalAlignment.Left; caja.Children.Add(accion); }

            if (_verComprobacion) cont.Children.Add(Comprobacion(a));
            return cont;
        }

        // El plegable: todo el detalle de hoy (layout usado, lineas de comprobacion, lo que no se leyo, saldo y diferencias).
        private UIElement Comprobacion(AnalisisArchivo a)
        {
            var cab = new StackPanel { Margin = new Thickness(0, 0, 6, 0) };
            string lay = a.Layout != null ? a.Layout.Nombre + (a.Layout.Origen == "empresa" ? " · v" + a.Layout.Version : "") : "Sin layout";
            cab.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0), Children = { Tema.Txt("Layout", 12, false, Tema.Texto2), Tema.Txt("  " + lay, 12, true) } });
            foreach (var g in a.Grupos)
            {
                if (!string.IsNullOrEmpty(g.Sugerencia.Motivo) && (g.Cuenta == null || !g.Confirmada))
                    cab.Children.Add(new TextBlock { Text = (g.Cuenta == null ? "" : "Cuenta sugerida: ") + g.Sugerencia.Motivo, FontSize = 12, Foreground = Tema.Texto2, Margin = new Thickness(0, 4, 0, 0), TextWrapping = TextWrapping.Wrap });
                if (g.AvisoContinuidad.Length > 0)
                    cab.Children.Add(new TextBlock { Text = g.AvisoContinuidad, FontSize = 12, Foreground = Tema.Texto2, Margin = new Thickness(0, 4, 0, 0), TextWrapping = TextWrapping.Wrap });
            }
            var cmp = a.Comprobante;
            if (cmp != null) cab.Children.Add(BloqueComprobacion(a, cmp));
            var bloqueSaldo = BloqueSaldo(a);
            if (bloqueSaldo != null) cab.Children.Add(bloqueSaldo);
            if (cmp != null && cmp.Estado != ComprobanteEstado.Cuadra && cmp.Motivos.Count > 0)
            {
                // No cuadra o no hay con que comprobarlo: el motivo completo, tal cual, sin recortar.
                Brush fondoM, textoM; Tema.Colores(cmp.Estado == ComprobanteEstado.NoCuadra ? Tono.Malo : Tono.Aviso, out fondoM, out textoM);
                var motivos = new StackPanel();
                foreach (var m in cmp.Motivos) motivos.Children.Add(new TextBlock { Text = m, FontSize = 12, Foreground = textoM, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 3) });
                cab.Children.Add(new Border { Background = fondoM, CornerRadius = new CornerRadius(8), Padding = new Thickness(10, 7, 10, 4), Margin = new Thickness(0, 8, 0, 0), Child = motivos });
            }
            var notas = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
            // Lo que ya dice el bloque «Comprobación» o los motivos no se repite como nota.
            Func<string, bool> yaDicho = x => cmp != null && (cmp.Confirmaciones.Contains(x) || cmp.Motivos.Contains(x) || x.StartsWith("El saldo no cuadra en") || x.Contains("se ignoraron por no tener una fecha válida") || x == cmp.TextoNoCuadra);
            foreach (var n in a.Notas.Concat(a.Mensaje.Length > 0 ? new[] { a.Mensaje } : new string[0]).Where(x => !x.StartsWith("No reconocí el banco") && !(a.Incompleto.Length > 0 && a.Incompleto.Contains(x)) && !yaDicho(x)).Take(4))
            {
                bool aviso = n.Contains("no se leyó completo") || n.Contains("no cuadra") || n.Contains("500") || n.Contains("tránsito") || n.Contains("revisión") || a.Estado == EstadoArchivo.Error;
                var chip = Tema.Chip(n.Length > 110 ? n.Substring(0, 107) + "…" : n, aviso ? Tono.Aviso : Tono.Neutro); chip.Margin = new Thickness(0, 0, 6, 6); chip.ToolTip = n; notas.Children.Add(chip);
            }
            if (notas.Children.Count > 0) cab.Children.Add(notas);
            // si el detalle es largo se desplaza solo el, sin quitarle el lugar a los movimientos
            var scroll = new ScrollViewer { Content = cab, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = 230 };
            return new Border { BorderBrush = Tema.Linea, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Margin = new Thickness(0, 8, 0, 0), Padding = new Thickness(10, 0, 4, 8), Child = scroll };
        }

        // Tarjeta de credito: por el saldo (sube con los cargos), por el tipo de la cuenta elegida o por el layout que leyo el archivo
        // (un PDF de tarjeta sin saldo, sin cuenta elegida todavia, tambien es tarjeta).
        private static bool EsTarjeta(AnalisisArchivo a)
        {
            if (a.Grupos.Any(x => x.SaldoDeuda || (x.Cuenta != null && x.Cuenta.Tipo == 2))) return true;
            var l = a.Layout;
            if (l == null) return false;
            string t = ((l.Nombre ?? "") + " " + (l.Pdf != null ? l.Pdf.Estrategia ?? "" : "")).ToLowerInvariant();
            return t.Contains("tarjeta");
        }

        // 3) cuatro cifras planas
        private UIElement Cifras(AnalisisArchivo a)
        {
            var g = new Grid { Margin = new Thickness(16, 0, 16, 10) };
            for (int i = 0; i < 4; i++) g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            int nuevos = a.TotalNuevos, total = a.TotalMovs;
            decimal cargos = a.Grupos.Sum(x => x.Movs.Sum(m => m.Cargo)), abonos = a.Grupos.Sum(x => x.Movs.Sum(m => m.Abono));
            var c1 = Cifra("Movimientos", nuevos.ToString("#,##0"), total > nuevos ? "de " + total.ToString("#,##0") + " en el archivo" : "nuevos a cargar");
            var c2 = Cifra("Cargos", Peso(cargos), null);
            var c3 = Cifra("Abonos", Peso(abonos), null);
            UIElement c4;
            bool tarjeta = EsTarjeta(a);
            string etiqueta = tarjeta ? "Deuda al cierre" : "Saldo final";
            var gs = a.Grupos.Count == 1 ? a.Grupos[0] : null;
            var vs = gs != null ? gs.Saldo : null;
            if (a.Grupos.Count > 1) c4 = Cifra(etiqueta, "—", "varias cuentas: ver comprobación");
            else if (vs == null) c4 = Cifra(etiqueta, "—", "elige la cuenta");
            else if (!vs.HayInicial) c4 = Cifra(etiqueta, "—", null, Tema.Boton("Capturar saldo inicial", (s, e) => CapturarSaldoInicial(a, gs), false, true));
            else
            {
                decimal valor = tarjeta ? Math.Abs(vs.Final) : vs.Final;
                string subt = null; bool rojo = false;
                if (vs.CoincideBanco == true) subt = "coincide con el banco";
                else if (vs.CoincideBanco == false && vs.FinalBanco.HasValue) { subt = "banco: " + Peso(tarjeta ? Math.Abs(vs.FinalBanco.Value) : vs.FinalBanco.Value); rojo = true; }
                c4 = Cifra(etiqueta, Peso(valor), subt, null, rojo);
            }
            var tarjetas = new[] { c1, c2, c3, c4 };
            for (int i = 0; i < 4; i++)
            {
                var f = (FrameworkElement)tarjetas[i]; f.Margin = new Thickness(i == 0 ? 0 : 4, 0, i == 3 ? 0 : 4, 0);
                Grid.SetColumn(f, i); g.Children.Add(f);
            }
            return g;
        }

        private static UIElement Cifra(string etiqueta, string valor, string subtitulo, Button enlace = null, bool subtituloRojo = false)
        {
            var s = new StackPanel();
            s.Children.Add(Tema.Txt(etiqueta, 11, false, Tema.Texto2));
            s.Children.Add(Tema.Txt(valor, 20, true));
            if (enlace != null) { enlace.Padding = new Thickness(0, 1, 0, 1); enlace.FontSize = 11; enlace.HorizontalAlignment = HorizontalAlignment.Left; s.Children.Add(enlace); }
            else
            {
                Brush rojoFondo, rojoTexto; Tema.Colores(Tono.Malo, out rojoFondo, out rojoTexto);
                s.Children.Add(Tema.Txt(subtitulo ?? " ", 11, subtituloRojo, subtituloRojo ? rojoTexto : Tema.Texto2));
            }
            return new Border { Background = Tema.Pagina, CornerRadius = new CornerRadius(8), Padding = new Thickness(12, 8, 12, 8), Child = s };
        }

        // 4) los movimientos: los nuevos van limpios; los que ya estaban, en gris y con su etiqueta
        private UIElement Tabla(AnalisisArchivo a)
        {
            var filas = new List<FilaVista>();
            foreach (var g in a.Grupos)
                foreach (var m in g.Movs.Take(400))
                    filas.Add(new FilaVista
                    {
                        Fecha = m.Fecha.ToString("dd/MM/yyyy"), Hora = m.Hora.HasValue ? m.Hora.Value.ToString(@"hh\:mm") : "", Descripcion = m.Descripcion + (m.Detalle.Length > 0 ? " · " + m.Detalle : ""),
                        Cargo = m.Cargo != 0 ? Tema.Dinero(m.Cargo) : "", Abono = m.Abono != 0 ? Tema.Dinero(m.Abono) : "", Saldo = m.Saldo.HasValue ? Tema.Dinero(m.Saldo.Value) : "", Tipo = m.Tipo, YaCargado = g.Repetidos.Contains(m)
                    });
            bool hayHora = filas.Any(f => f.Hora.Length > 0), haySaldo = filas.Any(f => f.Saldo.Length > 0);
            var dg = new DataGrid { ItemsSource = filas, Margin = new Thickness(0) };
            Func<string, string, double, bool, DataGridTextColumn> col = (enc, prop, ancho, der) =>
            {
                var c = new DataGridTextColumn { Header = enc, Binding = new System.Windows.Data.Binding(prop), Width = new DataGridLength(ancho) };
                if (der)
                {
                    var st = new Style(typeof(TextBlock)); st.Setters.Add(new Setter(TextBlock.TextAlignmentProperty, TextAlignment.Right)); c.ElementStyle = st;
                    var hs = new Style(typeof(System.Windows.Controls.Primitives.DataGridColumnHeader), (Style)Application.Current.FindResource(typeof(System.Windows.Controls.Primitives.DataGridColumnHeader))); hs.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty, HorizontalAlignment.Right)); c.HeaderStyle = hs;
                }
                return c;
            };
            dg.Columns.Add(col("Fecha", "Fecha", 84, false));
            if (hayHora) dg.Columns.Add(col("Hora", "Hora", 56, false));
            dg.Columns.Add(ColumnaDescripcion());
            dg.Columns.Add(col("Cargo", "Cargo", 100, true)); dg.Columns.Add(col("Abono", "Abono", 100, true));
            if (haySaldo) dg.Columns.Add(col("Saldo", "Saldo", 110, true));
            var rs = new Style(typeof(DataGridRow));
            var tr = new DataTrigger { Binding = new System.Windows.Data.Binding("YaCargado"), Value = true }; tr.Setters.Add(new Setter(Control.ForegroundProperty, Brushes.Gray));
            rs.Triggers.Add(tr); dg.RowStyle = rs;
            return new Border { BorderBrush = Tema.Linea, BorderThickness = new Thickness(0, 1, 0, 0), Child = dg };
        }

        // Descripcion (ocupa lo que sobra) con la etiqueta «ya cargado» a la derecha de la celda.
        private static DataGridTemplateColumn ColumnaDescripcion()
        {
            var dock = new FrameworkElementFactory(typeof(DockPanel));
            var chip = new FrameworkElementFactory(typeof(Border));
            chip.SetValue(DockPanel.DockProperty, Dock.Right);
            chip.SetValue(Border.BackgroundProperty, Tema.Pincel("#EEF0F3"));
            chip.SetValue(Border.CornerRadiusProperty, new CornerRadius(99));
            chip.SetValue(Border.PaddingProperty, new Thickness(8, 1, 8, 2));
            chip.SetValue(FrameworkElement.MarginProperty, new Thickness(8, 0, 0, 0));
            chip.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            chip.SetBinding(UIElement.VisibilityProperty, new System.Windows.Data.Binding("YaCargado") { Converter = new BooleanToVisibilityConverter() });
            var etiqueta = new FrameworkElementFactory(typeof(TextBlock));
            etiqueta.SetValue(TextBlock.TextProperty, "ya cargado");
            etiqueta.SetValue(TextBlock.FontSizeProperty, 11.0);
            etiqueta.SetValue(TextBlock.ForegroundProperty, Tema.Texto2);
            chip.AppendChild(etiqueta);
            dock.AppendChild(chip);
            var texto = new FrameworkElementFactory(typeof(TextBlock));
            texto.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding("Descripcion"));
            texto.SetBinding(FrameworkElement.ToolTipProperty, new System.Windows.Data.Binding("Tipo"));
            texto.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis);
            texto.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            dock.AppendChild(texto);
            return new DataGridTemplateColumn { Header = "Descripción", Width = new DataGridLength(1, DataGridLengthUnitType.Star), CellTemplate = new DataTemplate { VisualTree = dock } };
        }

        // ---------- comprobacion ----------
        // Una linea con su icono (✓ ! ✕ ·) y, si hace falta, un boton a la derecha.
        private static void LineaEstado(StackPanel filas, Tono tono, string texto, Button boton)
        {
            Brush fondo, color; Tema.Colores(tono, out fondo, out color);
            string glifo = tono == Tono.Bueno ? "✓" : tono == Tono.Malo ? "✕" : tono == Tono.Aviso ? "!" : "·";
            var icono = new Border { Width = 18, Height = 18, CornerRadius = new CornerRadius(9), Background = fondo, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 1, 8, 0),
                Child = new TextBlock { Text = glifo, FontSize = 11, FontWeight = FontWeights.Bold, Foreground = color, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
            var f = new DockPanel { Margin = new Thickness(0, 2, 0, 2), LastChildFill = true };
            DockPanel.SetDock(icono, Dock.Left); f.Children.Add(icono);
            if (boton != null) { boton.Margin = new Thickness(8, 0, 0, 0); DockPanel.SetDock(boton, Dock.Right); f.Children.Add(boton); }
            f.Children.Add(new TextBlock { Text = texto, FontSize = 12, Foreground = Tema.Texto, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center });
            filas.Children.Add(f);
        }

        // «Saldo inicial X (origen) + abonos − cargos = saldo final Y» y si el final coincide con el que trae el banco, por cada cuenta del archivo.
        private UIElement BloqueSaldo(AnalisisArchivo a)
        {
            var grupos = a.Grupos.Where(g => g.Saldo != null).ToList();
            if (grupos.Count == 0) return null;
            var filas = new StackPanel();
            foreach (var g in grupos)
            {
                var gg = g; var v = g.Saldo;
                string pref = a.Grupos.Count > 1 ? (g.CuentaArchivo.Length > 0 ? g.CuentaArchivo : "Sin cuenta") + ": " : "";
                if (!v.HayInicial)
                {
                    var capturar = Tema.Boton("Capturar saldo inicial", (s, e) => CapturarSaldoInicial(a, gg), false, true);
                    LineaEstado(filas, Tono.Aviso, pref + "Sin saldo inicial: la cuenta no tiene un saldo anterior en Comercial y el archivo no trae saldo. " + v.Texto + ". Con el saldo inicial capturado el saldo corrido queda correcto.", capturar);
                }
                else
                {
                    LineaEstado(filas, Tono.Neutro, pref + v.Texto, null);
                    LineaEstado(filas, v.CoincideBanco == true ? Tono.Bueno : v.CoincideBanco == false ? Tono.Aviso : Tono.Neutro, v.TextoBanco, null);
                }
                if (v.EsDeuda) LineaEstado(filas, Tono.Neutro, "Tarjeta de crédito: en el saldo la deuda se muestra negativa (el banco la da en positivo).", null);
            }
            var contenido = new StackPanel();
            contenido.Children.Add(Tema.Txt("Saldo", 12, true, Tema.Texto2));
            contenido.Children.Add(filas);
            return new Border { Background = Tema.Pagina, BorderBrush = Tema.Linea, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(12, 8, 12, 8), Margin = new Thickness(0, 10, 0, 0), Child = contenido };
        }

        private async void CapturarSaldoInicial(AnalisisArchivo a, GrupoCuenta g)
        {
            if (g.Cuenta == null || g.Saldo == null) return;
            var v = new VentanaSaldoInicial(_dueno, g.Cuenta.Nombre, g.Saldo.Fecha, a.Comprobante != null ? a.Comprobante.DeclSaldoInicial : null);
            v.ShowDialog();
            if (!v.Aceptado) return;
            try
            {
                long cuenta = g.Cuenta.Id; DateTime fecha = v.Fecha; decimal saldo = v.Saldo;
                await Task.Run(() => _ctx.Banco.GuardarSaldoInicial(cuenta, fecha, saldo));
                Analizador.Reevaluar(a, (cc, d, h) => _ctx.Banco.Existentes(cc, d, h), (cc, ff) => _ctx.Banco.SaldoAnterior(cc, ff), hh => _ctx.Banco.ArchivoYaCargado(hh), (cc, ff) => _ctx.Banco.SaldosIniciales(cc, ff));
                _mensaje = "";
            }
            catch (Exception ex) { _mensaje = "No se pudo guardar el saldo inicial: " + ex.Message; }
            Pintar();
        }

        // ---- solo para capturas de pantalla (BROSLMV_BANCOS_*): sin tocar datos ----
        public void PrepararFoto(string archivo, long cuenta)
        {
            var a = _items.FirstOrDefault(x => x.Nombre.IndexOf(archivo, StringComparison.OrdinalIgnoreCase) >= 0 && x.Grupos.Count > 0);
            if (a == null) return;
            var c = _cuentas.FirstOrDefault(x => x.Id == cuenta);
            if (c != null) Analizador.Asignar(a, a.Grupos[0], c, (cc, d, h) => _ctx.Banco.Existentes(cc, d, h), (cc, ff) => _ctx.Banco.SaldoAnterior(cc, ff), hh => _ctx.Banco.ArchivoYaCargado(hh), (cc, ff) => _ctx.Banco.SaldosIniciales(cc, ff));
            _sel = a; Pintar();
        }

        public Window VentanaRecalcularFoto(long cuenta, DateTime desde)
        {
            var v = new VentanaRecalcular(_ctx, _dueno, _cuentas.Where(x => x.Id == cuenta).ToList());
            v.PrevisualizarParaFoto(desde); v.Show(); return v;
        }

        public Window VentanaCapturaFoto()
        {
            var g = _sel != null ? _sel.Grupos.FirstOrDefault(x => x.Saldo != null) : null;
            if (g == null) return null;
            var v = new VentanaSaldoInicial(_dueno, g.Cuenta.Nombre, g.Saldo.Fecha, _sel.Comprobante != null ? _sel.Comprobante.DeclSaldoInicial : null);
            v.Show(); return v;
        }

        private async void AbrirRecalcular()
        {
            if (_cuentas.Count == 0) { _mensaje = "No hay cuentas en esta empresa."; Pintar(); return; }
            var v = new VentanaRecalcular(_ctx, _dueno, _cuentas);
            v.ShowDialog();
            if (v.Cambio)
            {
                await RecargarCuentasAsync();
                foreach (var a in _items.ToList()) Reanalizar(a);
            }
            Pintar();
        }

        private readonly Dictionary<AnalisisArchivo, VentanaDescartados> _ventanasDescartados = new Dictionary<AnalisisArchivo, VentanaDescartados>();

        // Una sola ventana por archivo: si ya esta abierta se trae al frente. No es modal.
        public VentanaDescartados VerDescartados(AnalisisArchivo a)
        {
            VentanaDescartados v;
            if (_ventanasDescartados.TryGetValue(a, out v) && v.IsLoaded)
            {
                if (v.WindowState == WindowState.Minimized) v.WindowState = WindowState.Normal;
                v.Activate(); v.Topmost = true; v.Topmost = false;
                return v;
            }
            v = new VentanaDescartados(a, _dueno);
            v.Closed += (s, e) => _ventanasDescartados.Remove(a);
            _ventanasDescartados[a] = v;
            v.Show();
            return v;
        }

        // Una linea por dato, en lenguaje llano: lo que se leyo contra lo que el propio documento dice.
        private UIElement BloqueComprobacion(AnalisisArchivo a, Comprobante c)
        {
            var filas = new StackPanel();
            Action<Tono, string, Button> linea = (tono, texto, boton) => LineaEstado(filas, tono, texto, boton);
            var ci = System.Globalization.CultureInfo.InvariantCulture;

            // 1) cuanto se leyo
            string leido = "Leí " + c.Leidos.ToString("#,##0") + (c.Leidos == 1 ? " movimiento" : " movimientos");
            if (c.PaginasTotal > 0) leido += " de " + c.PaginasTotal + (c.PaginasTotal == 1 ? " página" : " páginas");
            linea(c.Leidos > 0 ? Tono.Bueno : Tono.Malo, leido, null);
            if (c.PaginasSinTexto > 0)
                linea(Tono.Aviso, c.PaginasSinTexto + (c.PaginasSinTexto == 1 ? " página sin texto (es una imagen): puede haber movimientos que no pude leer. Pide el archivo en CSV o Excel." : " páginas sin texto (son imágenes): puede haber movimientos que no pude leer. Pide el archivo en CSV o Excel."), null);
            if (c.HojasIgnoradas.Count > 0)
                linea(Tono.Aviso, "El libro trae otras hojas con datos que no usé (" + string.Join(", ", c.HojasIgnoradas) + "). Si tienen movimientos, cárgalos por separado.", null);

            // 2) totales que declara el documento
            bool hayTotales = c.DeclDepositosN.HasValue || c.DeclRetirosN.HasValue || c.DeclDepositosImp.HasValue || c.DeclRetirosImp.HasValue;
            if (!hayTotales) linea(c.EsperaTotales ? Tono.Aviso : Tono.Neutro, c.EsperaTotales ? "No encontré los totales del banco en este archivo." : "El archivo no trae totales.", null);
            else
            {
                var dif = new List<string>();
                if (c.DeclRetirosImp.HasValue) dif.Add(BancoPdf.DifImporte(c.DeclRetirosImp.Value, c.LeidosRetirosImp, "cargos"));
                if (c.DeclDepositosImp.HasValue) dif.Add(BancoPdf.DifImporte(c.DeclDepositosImp.Value, c.LeidosDepositosImp, "abonos"));
                if (c.DeclDepositosN.HasValue) dif.Add(BancoPdf.DifCantidad(c.DeclDepositosN.Value, c.LeidosDepositosN, "depósitos"));
                if (c.DeclRetirosN.HasValue) dif.Add(BancoPdf.DifCantidad(c.DeclRetirosN.Value, c.LeidosRetirosN, "retiros"));
                string faltan = BancoPdf.TextoNoCuadra(dif);
                if (faltan.Length > 0) linea(Tono.Malo, "No cuadra con los totales del banco: " + faltan + ".", null);
                else
                {
                    var det = new List<string>();
                    if (c.DeclRetirosImp.HasValue) det.Add("cargos $" + c.LeidosRetirosImp.ToString("#,##0.00", ci));
                    if (c.DeclDepositosImp.HasValue) det.Add("abonos $" + c.LeidosDepositosImp.ToString("#,##0.00", ci));
                    if (c.DeclDepositosN.HasValue) det.Add(c.LeidosDepositosN + " depósitos");
                    if (c.DeclRetirosN.HasValue) det.Add(c.LeidosRetirosN + " retiros");
                    linea(Tono.Bueno, "Cuadra con los totales del banco (" + string.Join(", ", det) + ")", null);
                }
            }

            // 3) saldo corrido
            if (c.Cadena == CadenaSaldo.Rota) linea(Tono.Malo, "El saldo no cuadra en " + c.Rupturas + (c.Rupturas == 1 ? " renglón" : " renglones") + ": falta algún movimiento, el archivo está incompleto o se mezclaron cuentas.", null);
            else if (c.Cadena == CadenaSaldo.Verificada && c.ConSaldo == c.Leidos) linea(Tono.Bueno, "El saldo corrido cuadra", null);
            else if (c.Cadena == CadenaSaldo.Verificada) linea(Tono.Aviso, "El saldo corrido cuadra, pero solo " + c.ConSaldo + " de " + c.Leidos + " movimientos traen saldo", null);
            else linea(Tono.Neutro, "El archivo no trae saldo", null);

            // 3b) saldo anterior y saldo final que declara el estado de cuenta
            if (c.DeclSaldoInicial.HasValue && c.DeclSaldoFinal.HasValue)
            {
                decimal esperado = c.DeclSaldoInicial.Value + c.LeidosDepositosImp - c.LeidosRetirosImp;
                string det = "saldo anterior $" + c.DeclSaldoInicial.Value.ToString("#,##0.00", ci) + " + abonos $" + c.LeidosDepositosImp.ToString("#,##0.00", ci) + " − cargos $" + c.LeidosRetirosImp.ToString("#,##0.00", ci);
                if (Math.Abs(esperado - c.DeclSaldoFinal.Value) > 0.011m) linea(Tono.Malo, "No cuadra con el saldo del banco: " + det + " = $" + esperado.ToString("#,##0.00", ci) + " y el estado de cuenta dice saldo final $" + c.DeclSaldoFinal.Value.ToString("#,##0.00", ci), null);
                else linea(Tono.Bueno, "Cuadra con el saldo del banco (" + det + " = saldo final $" + c.DeclSaldoFinal.Value.ToString("#,##0.00", ci) + ")", null);
            }

            // 4) periodo
            if (c.PeriodoDesde.HasValue && c.PeriodoHasta.HasValue)
            {
                string per = "Periodo del " + c.PeriodoDesde.Value.ToString("dd/MM") + " al " + c.PeriodoHasta.Value.ToString("dd/MM");
                bool fuera = c.FechaMin.HasValue && c.FechaMax.HasValue && (c.FechaMin.Value < c.PeriodoDesde.Value || c.FechaMax.Value > c.PeriodoHasta.Value);
                if (fuera) linea(Tono.Malo, per + ": hay movimientos fuera del periodo (del " + c.FechaMin.Value.ToString("dd/MM/yyyy") + " al " + c.FechaMax.Value.ToString("dd/MM/yyyy") + ")", null);
                else linea(Tono.Bueno, per + ": todas las fechas dentro", null);
            }

            // 5) lo que no se uso
            if (c.DescartadosTotal > 0)
            {
                string t = c.DescartadosTotal.ToString("#,##0") + (c.DescartadosTotal == 1 ? " renglón que no usé" : " renglones que no usé");
                if (c.DescartadosConImporte > 0) t += " (" + c.DescartadosConImporte + (c.DescartadosConImporte == 1 ? " parece un movimiento)" : " parecen movimientos)");
                linea(c.DescartadosConImporte > 0 ? Tono.Aviso : Tono.Neutro, t, Tema.Boton("Ver qué no se leyó", (s, e) => VerDescartados(a), false, true));
            }

            var caja = new Border { Background = Tema.Pagina, BorderBrush = Tema.Linea, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(12, 8, 12, 8), Margin = new Thickness(0, 10, 0, 0) };
            var contenido = new StackPanel();
            contenido.Children.Add(Tema.Txt("Comprobación", 12, true, Tema.Texto2));
            contenido.Children.Add(filas);
            caja.Child = contenido;
            return caja;
        }

        // ---------- cargar ----------
        public async void CargarListos()
        {
            var listos = _items.Where(i => i.Estado == EstadoArchivo.Listo).ToList();
            if (listos.Count == 0) return;
            _btnCargar.IsEnabled = false; _mensaje = "Cargando…"; Pintar();
            int total = 0, archivos = 0, omitidos = 0; string errorArchivo = null, errorMotivo = null;
            var saldos = new List<ResultadoSaldo>();
            await Task.Run(() =>
            {
                foreach (var a in listos)
                {
                    try
                    {
                        var grupos = a.Grupos.Where(g => g.MovsNuevos.Any()).Select(g => new GrupoACargar { Cuenta = g.Cuenta.Id, Todos = g.Movs.ToList(), Repetidos = new HashSet<BancoMov>(g.Repetidos), SaldoDeuda = g.SaldoDeuda }).ToList();
                        if (grupos.Count == 0) continue;
                        var res = _ctx.Banco.CargarGrupos(grupos, a.Nombre, a.Hash, a.Layout != null ? a.Layout.Id : null);
                        total += res.Cargados; omitidos += res.Omitidos; archivos++; saldos.AddRange(res.Saldos);
                        MoverAProcesados(a);
                    }
                    catch (Exception ex) { errorArchivo = a.Nombre; errorMotivo = ex.Message; break; }
                }
            });
            string movs = total.ToString("#,##0") + (total == 1 ? " movimiento" : " movimientos");
            if (errorArchivo == null) _mensaje = "Se cargaron " + movs + " de " + archivos + (archivos == 1 ? " archivo" : " archivos") + (omitidos > 0 ? "; " + omitidos.ToString("#,##0") + " ya estaban (los cargó alguien más mientras tanto)" : "");
            else if (archivos > 0) _mensaje = "Se cargaron " + archivos + (archivos == 1 ? " archivo" : " archivos") + " (" + movs + (omitidos > 0 ? "; " + omitidos.ToString("#,##0") + " ya estaban" : "") + "); falló «" + errorArchivo + "»: " + errorMotivo.TrimEnd('.', ' ') + ". Lo cargado sí quedó en Comercial.";
            else _mensaje = "No se cargó «" + errorArchivo + "»: " + errorMotivo;
            foreach (var r in saldos)
            {
                var cta = _cuentas.FirstOrDefault(x => x.Id == r.Cuenta);
                _mensaje += " · " + (cta != null ? cta.Nombre + ": " : "") + r.Resumen + (r.Ajustados > 0 ? " (se ajustó el saldo de " + r.Ajustados.ToString("#,##0") + " renglones)" : "") +
                    (r.SinSaldoInicial ? ". SIN SALDO INICIAL: el saldo empezó en cero; captura el saldo inicial y usa «Recalcular saldo…»" : "") + (r.Diferencias > 0 ? ". " + r.TextoDiferencias : "");
            }
            await RecargarCuentasAsync();
            if (errorArchivo == null) await AvisarSiHayRepetidos();
            foreach (var a in _items.Where(i => i.Estado == EstadoArchivo.Listo && !File.Exists(i.Ruta)).ToList()) { _items.Remove(a); if (_sel == a) _sel = null; }
            foreach (var a in _items.ToList()) if (a.Estado != EstadoArchivo.SinLayout && a.Estado != EstadoArchivo.Error) Reanalizar(a);
            Pintar();
        }

        private void MoverAProcesados(AnalisisArchivo a)
        {
            if (!EnCarpeta(a.Ruta)) return;
            try
            {
                string dir = Path.Combine(_carpeta, "Procesados", DateTime.Now.ToString("yyyy-MM")); Directory.CreateDirectory(dir);
                string destino = Path.Combine(dir, a.Nombre); int n = 1;
                while (File.Exists(destino)) destino = Path.Combine(dir, Path.GetFileNameWithoutExtension(a.Nombre) + " (" + (++n) + ")" + Path.GetExtension(a.Nombre));
                File.Move(a.Ruta, destino);
            }
            catch { }
        }

        // Si el estado de cuenta ya trae el mismo movimiento varias veces (lo dejo otro cargador), lo avisa sin tocar nada.
        private async Task AvisarSiHayRepetidos()
        {
            try
            {
                var grupos = await Task.Run(() => _ctx.Banco.DuplicadosExistentes(DateTime.Today.AddDays(-45)));
                int sobran = RevisionDuplicados.TotalSobrantes(grupos);
                if (sobran > 0) _mensaje = (string.IsNullOrEmpty(_mensaje) ? "" : _mensaje + " · ") + "Ojo: hay " + sobran + " renglones repetidos en el estado de cuenta (no los cargó Bancos). Revísalos en «Duplicados…».";
            }
            catch (Exception ex) { AgregarAviso("No pude revisar si hay renglones repetidos en el estado de cuenta: " + ex.Message); }
            try
            {
                var otros = await Task.Run(() => _ctx.Banco.OtrosCargadores(3));
                if (otros.Count > 0)
                {
                    var o = otros[0];
                    _mensaje = (string.IsNullOrEmpty(_mensaje) ? "" : _mensaje + " · ") + "Otro cargador (" + o.Nombre + ") agregó " + o.Renglones + " renglones desde el " + o.Desde.ToString("dd/MM") + ": si sigue cargando a la vez que Bancos aparecerán repetidos.";
                }
            }
            catch (Exception ex) { AgregarAviso("No pude revisar si otra herramienta está cargando al estado de cuenta: " + ex.Message); }
        }

        // «Más ▾»: lo que no es la accion principal. Los manejadores son los de siempre.
        private void MenuMas(Button ancla)
        {
            var m = new ContextMenu { PlacementTarget = ancla, Placement = System.Windows.Controls.Primitives.PlacementMode.Top };
            Action<string, Action, bool> item = (texto, accion, activo) =>
            {
                var mi = new MenuItem { Header = texto, IsEnabled = activo };
                mi.Click += (s, e) => accion();
                m.Items.Add(mi);
            };
            item("Duplicados…", AbrirDuplicados, true);
            item("Recalcular saldo…", AbrirRecalcular, true);
            item("Deshacer última carga", DeshacerUltima, true);
            m.Items.Add(new Separator());
            item("Quitar archivo", () => { if (_sel == null) return; _items.Remove(_sel); _sel = _items.FirstOrDefault(); _verComprobacion = false; Pintar(); }, _sel != null);
            m.IsOpen = true;
        }

        private void AbrirDuplicados()
        {
            var v = new VentanaDuplicados(_ctx, _dueno);
            v.ShowDialog();
            if (v.Cambio) { foreach (var a in _items.ToList()) Reanalizar(a); }
            Pintar();
        }

        private async void DeshacerUltima()
        {
            if (MessageBox.Show(_dueno, "¿Deshacer tu última carga?", "Bancos", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            try { _mensaje = await Task.Run(() => _ctx.Banco.DeshacerUltima()); } catch (Exception ex) { _mensaje = "No se pudo deshacer: " + ex.Message; }
            foreach (var a in _items.ToList()) Reanalizar(a);
            Pintar();
        }
    }
}
