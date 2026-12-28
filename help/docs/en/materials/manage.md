# Manage your materials

Create a variant for a different heat treatment or material thickness to make it available in every project. For a single load case, [adjusting the material on the segment](../projects/material.md#adjust) may be enough.

## Start from an existing material

For a locked material, **Create copy…** gives you an editable version. For one of your own entries, use **Duplicate**. Give the variant a unique designation, for example by including the delivery condition, and check its properties before saving.

## Create a material

**New material** opens a blank editor. Enter a designation, Young’s modulus, a strength type and its value. Include density if you need self-weight.

<figure class="spandraft-detail" style="--screenshot-width: 18rem"><img src="../assets/screenshots/werkstoffeditor.png" alt="Material editor with separate fields for strength type and value."></figure>

Use **Note** to record the thickness range or delivery condition for which the [properties](properties.md) apply. **Save** adds the entry to **My materials**.

## Copy a material from a project { #project }

Under **In project**, **Save to library…** copies the material into your collection. This action appears only if neither the built-in catalog nor your own entries already contain a matching material.

**Same name, different properties?** Use a new designation to keep both versions. Confirming replacement updates the existing library entry. Open and saved projects retain their own values.

## Edit or delete your entries

Under **My materials**, **Edit…** opens the saved entry. **Delete** removes it after confirmation. Neither action changes materials in existing projects.

[Restore a previous library version](../files/libraries.md)

[Export and import materials](../files/exchange.md)
