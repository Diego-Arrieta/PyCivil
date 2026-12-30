"""Demostracion de formularios WPF y XAML en pyCivil (Fase 7)."""

import time
from pycivil import civil, forms


XAML_WINDOW = """
<Window xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
        xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
        Title="pyCivil XAML Demo" Width="380" Height="190"
        WindowStartupLocation="CenterOwner" Background="#1E1E1E" Foreground="#D4D4D4">
  <StackPanel Margin="16">
    <TextBlock Text="Ingresa un prefijo de capa:" Margin="0,0,0,8" />
    <TextBox x:Name="PrefixBox" Text="PYCIVIL_" Padding="6,4" />
    <StackPanel Orientation="Horizontal" HorizontalAlignment="Right" Margin="0,16,0,0">
      <Button x:Name="CancelBtn" Content="Cancelar" Width="84" Margin="0,0,8,0" IsCancel="True" />
      <Button x:Name="OkBtn" Content="Aceptar" Width="84" IsDefault="True" />
    </StackPanel>
  </StackPanel>
</Window>
"""


class PrefixDialog(forms.WPFWindow):
    def __init__(self):
        forms.WPFWindow.__init__(self, XAML_WINDOW, literal_string=True)
        self.prefix = None
        self.OkBtn.Click += self.on_ok

    def on_ok(self, sender, args):
        self.prefix = self.PrefixBox.Text
        self.close()


def main():
    layers = [item["name"] for item in civil.layers.list_layers()]
    if layers:
        picked = forms.SelectFromList.show(
            layers,
            title="Selecciona capas",
            multiselect=True,
            button_name="Usar capas",
        )
        if not picked:
            forms.toast("Operación cancelada.", title="pyCivil")
            return
    else:
        picked = ["0"]

    dlg = PrefixDialog()
    dlg.show_dialog()
    if not dlg.prefix:
        return

    with forms.ProgressBar("Procesando capas...", cancellable=True) as pb:
        total = len(picked)
        for idx, layer_name in enumerate(picked, 1):
            if pb.cancelled:
                forms.toast("Cancelado por el usuario.", title="pyCivil")
                return
            pb.update_progress(idx, total, "Revisando {0}{1}".format(dlg.prefix, layer_name))
            time.sleep(0.05)

    forms.toast("Procesadas {0} capa(s) con prefijo '{1}'.".format(len(picked), dlg.prefix), title="pyCivil")


main()
