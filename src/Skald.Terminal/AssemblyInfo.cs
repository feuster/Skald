using System.Runtime.CompilerServices;

// Grants Skald.Tests access to internal types (e.g. TerminalGraphicIO's pure,
// console-free helper methods for Bug #60's side-flow-text-beside-picture
// logic) so they can be unit tested directly without needing a real console.
[assembly: InternalsVisibleTo("Skald.Tests")]
