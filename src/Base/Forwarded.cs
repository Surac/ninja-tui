// The file basics live in ninja-media.dll, the layer below; these forwards keep programs that name them in
// ninja-tui working.
using System.Runtime.CompilerServices;

[assembly: TypeForwardedTo(typeof(NjTui.FileGuard))]
[assembly: TypeForwardedTo(typeof(NjTui.FileSave))]
[assembly: TypeForwardedTo(typeof(NjTui.FileSystem))]
[assembly: TypeForwardedTo(typeof(NjTui.FileSystemEntry))]
[assembly: TypeForwardedTo(typeof(NjTui.Stdio))]
[assembly: TypeForwardedTo(typeof(NjTui.TextEncoding))]
