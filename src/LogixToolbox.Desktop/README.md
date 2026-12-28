# ControlLogix Toolbox — Windows app

A practical desktop toolbox for working with Studio 5000 Logix controller project backups.

## Start here

Download the newest `ControlLogixToolbox-Setup-win-x64.exe` from [GitHub Releases](https://github.com/alexbooker77/ra-logix-designer-vcs-custom-tools/releases). For now there is one continuously updated early-access installer rather than separate Beta and Stable installers. Once installed, use **Tools → Check for updates**.

## Operations

| Operation | What it does |
| --- | --- |
| Organize PLC Backups | Select a site and backup source, preview estimated PLC/date folders, generate an inventory, and optionally copy files into the proposed structure. |
| Extract L5X → folder | Split an L5X project export into structured files. |
| Build L5X ← folder | Rebuild an L5X from its extracted folder, optionally comparing it with the original. |
| Validate L5X round-trip | Compare an extracted/rebuilt project with an original L5X export and save a detailed report. |
| Convert ACD → L5X | Optional export via a locally configured licensed Rockwell SDK worker, where supported. |

The **Tools** menu also offers update checks, installed prerequisite versions, and a link to current installers.

## Engineering notes

PLC names inferred from ACD filenames and filesystem dates are not authoritative controller identities or engineering change dates. Review the organizer's `Unknown` entries and the evidence in its CSV report.

L5X structural comparison does not replace Studio 5000 project verification or prove functional equivalence. Reconstructed projects require suitable engineering validation before controller use.

Ordinary L5X features do not need the Rockwell SDK. ACD conversion requires installing and configuring the compatible licensed SDK locally. The public Windows installer does not contain proprietary Rockwell components.
