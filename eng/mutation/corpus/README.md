# Mutation-oracle regression corpus

C#-invalid programs that vib-self (managed and native stage2) accepted or crashed on (docs/MUTATION.md).
Any such accept is a defect.
`run-mutation.sh ci` runs every file here unmodified, as a baseline probe. `<KEY>.cs` is a reduced campaign
repro and `hand-*.cs` a hand-written one. While a key is listed in `../known-open-ids.txt` its files are
reported but do not fail the gate. Once its fix lands, remove the key from that file, and these files then
keep it fixed. Do not edit a file to make it pass; add a new file for a new shape.

`hand-c6-*.cs` are hand-minimized shapes that c6 self accepted before its fixes (c6 replay, the self-fix test
classes, and campaign-6 with its hand triage), and `c6-<KEY>.cs` a campaign or CI repro that c6 accepted for a key
whose older corpus files c6 rejected. `hand-c6-CS0220-enum-long-analyzer.cs` differs: self rejected it, but the
tool's in-process Analyzer crashed on it.

The gate reads only the files at the top level of this directory.
