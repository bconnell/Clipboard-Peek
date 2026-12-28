# Third party notices

Clipboard Peek itself is MIT-licensed. It uses Avalonia 12.1.4, the associated graphics and interop packages and a self-contained .NET 10 runtime. The reviewed portable dependency inventory is [licenses/portable-dependencies.json](licenses/portable-dependencies.json). The accompanying directory contains the corresponding license and third-party notice texts from the exact resolved packages and, where necessary, the upstream source at the declared package revision. Identical notices are kept once.

The release validator checks both NuGet content and signed archive SHA-512 identities, extracted package member bytes, target runtime version and SHA-256 of the retained notices. These are distinct identities: NuGet's [content hash excludes signing metadata](https://github.com/NuGet/Home/wiki/Nupkg-Metadata-File). A changed SDK, package, runtime, graph or notice requires review and regeneration of the inventory before release. The inventory includes transitive and build-only packages, including some platform-specific packages not embedded in a particular target. It does not claim every dependency is distributed or constitute legal certification.

The running executable is the single portable application file. The separate license texts and checksums in its distribution archive are not required to execute it and must remain with the redistributed archive.
