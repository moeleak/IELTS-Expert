import IELTSCore
import SwiftUI

/// An activity that plays sounds or has something to save.
protocol Exercise: AnyObject {
    func save()
    /// Saves and stops the sound, but the exercise can go on.
    func pause()
    func resume()
    /// Saves and stops everything for good.
    func close()
}

extension Exercise {
    func save() {}
    func resume() {}
}

extension ExamRun: Exercise {
    func pause() {
        audio?.pause()
        save()
    }

    /// A mock exam has no button to go on with its recording.
    func resume() {
        if isLiveMock, hasStarted, let audio, audio.currentTime < audio.duration { audio.play() }
    }
}

extension WritingRun: Exercise {
    func pause() { save() }
}

extension IntensiveRun: Exercise {
    func pause() { audio.pause() }
}

extension SpellingRun: Exercise {
    func pause() { stop() }
}

extension View {
    /// Ends an exercise together with its screen.
    func ending(_ exercise: some Exercise) -> some View { modifier(ExerciseEnd(exercise: exercise)) }
}

private struct ExerciseEnd: ViewModifier {
    @Environment(Navigator.self) private var navigator
    @State private var visit: Int?
    let exercise: any Exercise

    func body(content: Content) -> some View {
        content
            .onAppear {
                if visit != nil { exercise.resume() }
                visit = navigator.visit
                navigator.exercise = exercise
            }
            .onDisappear {
                // Closing the window leaves the exercise open. It comes back with the window when only the settings kept the app running.
                if visit == navigator.visit { exercise.pause() } else { exercise.close() }
            }
    }
}
