# Units and language

**Edit → Settings…** controls units, display precision and language. **OK** applies the settings to all windows and the report.

## Units { #units }

Choose **Mechanical engineering**, **Structural engineering** or **US customary** to set all units at once. You can then change individual units.

| Quantity | Mechanical engineering | Structural engineering | US customary |
| --- | --- | --- | --- |
| Beam length / position | mm | m | ft |
| Section dimensions, deflection | mm | mm | in |
| Area *A* | mm² | cm² | in² |
| Second moment of area *I* | mm⁴ | cm⁴ | in⁴ |
| Section modulus *W* | mm³ | cm³ | in³ |
| Force, axial force | N | kN | kip |
| Moment | N·m | kN·m | kip·ft |
| Distributed load | N/m | kN/m | kip/ft |
| Young’s modulus | GPa | GPa | ksi |
| Stress, strength value | MPa | MPa | ksi |
| Translational spring stiffness | N/mm | kN/m | kip/in |
| Rotational spring stiffness | N·m/rad | kN·m/rad | kip·ft/rad |

Rotation (rad) and density (kg/m³) have fixed units. Changing an individual unit switches the profile to **Custom**.

!!! note "Changing units or rounding preserves the model"

    SpanDraft calculates and stores values in SI units. Units and number formatting affect input and display only. The physical model and calculated results stay the same.

[Set precision, rounding and powers of ten](numbers.md)

## Language and region

**User interface language** sets the language of menus, dialogs, messages and the manual.

**Regional format** controls the decimal separator for input and output and the date format independently. The same number can appear as 12.5 or 12,5.

Restart SpanDraft to apply changes to either language or regional format.

## Libraries { #libraries }

**Location** shows the folder with your section and material libraries. **Change…** chooses another folder, the folder icon opens it. This change also takes effect with **OK** only.

[Change the location and back up libraries](../files/libraries.md#location)

## Messages

| Message | What to do |
| --- | --- |
| *Confirm or cancel the active edit before applying changes to its input units. Your pending settings are retained.* | Close the open sketch dialog with **OK** or **Cancel**, then choose **OK** in Settings. |
| *The settings could not be saved.* | Try again. If the problem persists, check write permissions and free space in your user profile. |
