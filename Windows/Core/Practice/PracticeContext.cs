using IELTSExpert.Core.Library;
using IELTSExpert.Core.Storage;

namespace IELTSExpert.Core.Practice;

/// <summary>What every exercise needs.</summary>
/// <param name="Time">Its timers run on the thread of the interface, and its time stamps stop while the computer sleeps.</param>
public sealed record PracticeContext(LibraryContent Content, RecordStore Store, AudioOutputFactory Audio, TimeProvider Time);
