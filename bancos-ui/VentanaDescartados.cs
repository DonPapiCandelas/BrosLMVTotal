// BrosLMV - Botones personalizados para CONTPAQi Comercial PRO
// Copyright (C) 2026 Cristofer Candelas Garcia
// GPL-3.0-or-later. Ver LICENSE en la raiz del repositorio.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using BrosLMV.Bancos.Carga;
using BrosLMV.Bancos.Motor;

namespace BrosLMV.BancosUI
{
    // «Lo que no se leyó»: los renglones del archivo que el lector vio y no usó. Primero los que parecían movimientos.
    // No es modal: se puede dejar abierta junto al archivo original y seguir trabajando en la bandeja.
    public class VentanaDescartados : Window
    {
        private sealed class FilaVista
        {
            public string Donde { get; set; } public string Renglon { get; set; } public string Motivo { get; set; } public bool Parecio { get; set; }
        }

        private readonly List<FilaVista> _filas;

        public VentanaDescartados(AnalisisArchivo a, Window dueno)
        {
            Owner = dueno;
            var c = a.Comprobante;
            _filas = c.Descartados.OrderByDescending(d => d.ParecioMovimiento)
                .Select(d => new FilaVista { Donde = d.Donde, Renglon = d.Texto, Motivo = d.Motivo, Parecio = d.ParecioMovimiento }).ToList();

            Title = "Bancos — Lo que no se leyó";
            var area = SystemParameters.WorkArea;
            Width = Math.Min(980, area.Width * 0.92); Height = Math.Min(600, area.Height * 0.92);
            MinWidth = Math.Min(560, Width); MinHeight = Math.Min(320, Height);
            WindowStartupLocation = dueno != null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen;
            Background = Tema.Pagina;

            var raiz = new Grid { Margin = new Thickness(20, 16, 20, 16) };
            raiz.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            raiz.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            raiz.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var cab = new StackPanel();
            cab.Children.Add(Tema.Txt("Lo que no se leyó", 16, true));
            cab.Children.Add(Tema.Txt(a.Nombre, 12, false, Tema.Texto2));
            string cuenta = c.DescartadosTotal + (c.DescartadosTotal == 1 ? " renglón no se usó" : " renglones no se usaron");
            if (c.DescartadosConImporte > 0) cuenta += " · " + c.DescartadosConImporte + (c.DescartadosConImporte == 1 ? " parece un movimiento (en color)" : " parecen movimientos (en color)");
            cab.Children.Add(new TextBlock { Text = cuenta + ". Compáralos con el original: si alguno es un movimiento, no lo cargues sin revisarlo.", FontSize = 12, Foreground = Tema.Texto2, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) });
            if (c.DescartadosTotal > c.Descartados.Count)
                cab.Children.Add(new TextBlock { Text = "Se muestran los primeros " + c.Descartados.Count + " de " + c.DescartadosTotal.ToString("#,##0") + ".", FontSize = 12, Foreground = Tema.Pincel("#7A4E00"), Margin = new Thickness(0, 4, 0, 0) });
            cab.Margin = new Thickness(0, 0, 0, 10);
            Grid.SetRow(cab, 0); raiz.Children.Add(cab);

            // filas armadas a mano en una cuadricula compartida: el texto largo ajusta y la fila crece (no se corta)
            var lista = new StackPanel();
            Grid.SetIsSharedSizeScope(lista, true);
            Func<string, string, string, bool, bool, Border> fila = (d, r, m, encabezado, parecio) =>
            {
                var g = new Grid();
                g.ColumnDefinitions.Add(new ColumnDefinition { SharedSizeGroup = "donde", Width = GridLength.Auto, MinWidth = 80 });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.2, GridUnitType.Star) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                Brush fondo, color; Tema.Colores(Tono.Aviso, out fondo, out color);
                Brush texto = encabezado ? Tema.Texto2 : parecio ? color : Tema.Texto;
                string[] t = { d, r, m };
                for (int k = 0; k < 3; k++)
                {
                    var tb = new TextBlock { Text = t[k], FontSize = 12, FontWeight = encabezado ? FontWeights.SemiBold : FontWeights.Normal, Foreground = texto, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(8, 5, 8, 5), VerticalAlignment = VerticalAlignment.Top };
                    Grid.SetColumn(tb, k); g.Children.Add(tb);
                }
                return new Border { Child = g, Background = parecio ? fondo : Brushes.Transparent, BorderBrush = Tema.Linea, BorderThickness = new Thickness(0, 0, 0, 1) };
            };
            lista.Children.Add(fila("Dónde", "Renglón", "Por qué no se usó", true, false));
            foreach (var f in _filas) lista.Children.Add(fila(f.Donde, f.Renglon, f.Motivo, false, f.Parecio));
            var caja = new Border { Background = Tema.Superficie, BorderBrush = Tema.Linea, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Child = new ScrollViewer { Content = lista, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }, ClipToBounds = true };
            Grid.SetRow(caja, 1); raiz.Children.Add(caja);

            var botones = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
            var copiar = Tema.Boton("Copiar", null);
            copiar.Click += (s, e) =>
            {
                try { Clipboard.SetText(ComoTexto()); copiar.Content = "Copiado"; } catch (Exception ex) { MessageBox.Show(this, "No se pudo copiar: " + ex.Message, "Bancos", MessageBoxButton.OK, MessageBoxImage.Warning); }
            };
            copiar.Margin = new Thickness(0, 0, 8, 0);
            botones.Children.Add(copiar);
            botones.Children.Add(Tema.Boton("Cerrar", (s, e) => Close(), true));
            Grid.SetRow(botones, 2); raiz.Children.Add(botones);
            Content = raiz;
        }

        private string ComoTexto()
        {
            var sb = new StringBuilder();
            sb.AppendLine("Dónde\tRenglón\tPor qué no se usó");
            foreach (var f in _filas) sb.AppendLine(f.Donde + "\t" + f.Renglon + "\t" + f.Motivo);
            return sb.ToString();
        }
    }
}
