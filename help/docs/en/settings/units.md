# Units, language and library folder

Use **Edit → Settings…** to choose how SpanDraft displays numbers and units, which language it uses and where it stores your libraries. Choose **OK** to apply the settings to all windows.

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

## Choose a custom library folder { #libraries }

Under **Libraries → Location**, the path points to the folder that holds your sections, your own materials and the version history of both libraries. The folder icon opens it. Changing the folder leaves project files where they are.

<figure class="spandraft-dialog"><img src="../assets/screenshots/bibliotheksordner.png" alt="Library settings showing the location, Change button and folder icon"></figure>

On Windows the default folder is `%USERPROFILE%\SpanDraft\Libraries`. Paste this path into the File Explorer address bar. `%USERPROFILE%` refers to your Windows user folder. The example uses an account named “User”.

<ol class="spandraft-steps">
  <li><strong>Choose a destination</strong><br>Select <b>Change …</b>. Choose an empty folder to copy your libraries there. If you have already moved the folder, select the folder containing the library files.</li>
  <li><strong>Read the preview</strong><br>SpanDraft checks the folder and shows which libraries it will copy, update or use from the destination. Check both libraries even if you only intended to change one.</li>
  <li><strong>Confirm the change</strong><br>Choose <b>OK</b> to switch folders. The previous folder remains unchanged. Choose <b>Cancel</b> to discard the selection.</li>
</ol>

**The destination contains a different library.** Compare the two libraries. **Use existing** switches to the library at the destination. SpanDraft keeps the collections separate. To add just a few entries, stay in the current folder and [import the entries](../files/exchange.md#import).

**You are returning to a previous folder.** If SpanDraft recognizes an earlier version of the same library there, it brings that copy up to date. To return to the earlier version instead, open the [version history](../files/libraries.md#history).

**The current folder is unavailable.** Read the preview carefully. If it says SpanDraft will start with empty libraries, it cannot copy your existing entries. [Restore access first](../files/troubleshooting.md#folder).

Use a network or cloud folder on only one computer at a time. Wait for synchronization to finish before switching computers.

## Messages

| Message | What to do |
| --- | --- |
| *Confirm or cancel the active edit before applying changes to its input units. Your pending settings are retained.* | Close the open sketch dialog with **OK** or **Cancel**, then choose **OK** in Settings. |
| *The settings could not be saved.* | Try again. If the problem persists, check write permissions and free space in your user profile. |
