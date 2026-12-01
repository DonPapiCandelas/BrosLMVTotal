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

// PaginaAjustes.xaml.cs -- una sola página con navegación interna simple: Empresas, Descarga automática, Salud, Actividad y Avanzado.
// Cada sección es la página que ya existía (se crea la primera vez que se abre). Acepta destino interno: «ajustes:salud».

using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using BrosLMV.DescargasUI.Controles;

namespace BrosLMV.DescargasUI.Paginas
{
    public partial class PaginaAjustes : UserControl, INavegable
    {
        private readonly Sesion _s;
        private readonly Action<string> _ir;
        private readonly Dictionary<string, UserControl> _secciones = new Dictionary<string, UserControl>();

        public PaginaAjustes(Sesion sesion, Action<string> navegar)
        {
            InitializeComponent();
            _s = sesion; _ir = navegar;
            Loaded += (s, e) => { if (Seccion.Content == null) Mostrar("empresas"); };
        }

        public void Abrir(string parametro)
        {
            // «empresas:nueva» abre directo el asistente de alta.
            string seccion = parametro, detalle = null;
            int i = parametro.IndexOf(':');
            if (i > 0) { seccion = parametro.Substring(0, i); detalle = parametro.Substring(i + 1); }
            Mostrar(seccion);
            if (seccion == "empresas" && detalle == "nueva" && _secciones.TryGetValue("empresas", out var p)) ((PaginaEmpresas)p).NuevaEmpresa();
        }

        private void Tab_Checked(object sender, RoutedEventArgs e)
        {
            if (!IsLoaded && Seccion == null) return;
            Mostrar((string)((RadioButton)sender).Tag);
        }

        private void Mostrar(string clave)
        {
            var tab = clave == "salud" ? TabSalud : clave == "automatizacion" ? TabAutomatizacion : clave == "actividad" ? TabActividad : clave == "avanzado" ? TabAvanzado : TabEmpresas;
            if (tab.IsChecked != true) { tab.IsChecked = true; return; }   // dispara Tab_Checked -> vuelve aquí ya marcada
            if (!_secciones.TryGetValue(clave, out var pagina))
            {
                switch (clave)
                {
                    case "salud": pagina = new PaginaSalud(_s); break;
                    case "automatizacion": pagina = new PaginaAutomatizacion(); break;
                    case "actividad": pagina = new PaginaRegistro(_s); break;
                    case "avanzado": pagina = new PaginaAvanzado(_s); break;
                    default: pagina = new PaginaEmpresas(_s, _ir); break;
                }
                _secciones[clave] = pagina;
            }
            Seccion.Content = pagina;
        }
    }
}
