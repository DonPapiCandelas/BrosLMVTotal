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

using System.Windows;

namespace BrosLMV.DescargasUI
{
    public partial class ConexionWindow : Window
    {
        internal Configuracion Resultado { get; private set; }

        public ConexionWindow()
        {
            InitializeComponent();
        }

        private void Guardar_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(TxtConn.Text))
            {
                MessageBox.Show(this, "Escribe la conexión a la base de datos.", "Falta información", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            Resultado = new Configuracion { CadenaConexion = TxtConn.Text.Trim() };
            Resultado.Guardar();
            DialogResult = true;
            Close();
        }
    }
}
