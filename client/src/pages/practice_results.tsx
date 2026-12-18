import { useNavigate } from "react-router-dom";
import type { PracticeMistake } from "./practice_play";
import { useState } from "react";

interface PracticeResultsProps {
    correctAnswers: number;
    totalQuestions: number;
    mistakes: PracticeMistake[];
}

export default function PracticeResults({
    correctAnswers,
    totalQuestions,
    mistakes,
}: PracticeResultsProps) {
    const navigate = useNavigate();
    const [showMistakes, setShowMistakes] = useState(false);
    return (
        <div className="practice-results">
            <h2 className="page-title">Practice completed!</h2>

            <p className="play__verdict">
                {correctAnswers} / {totalQuestions} correct
            </p>

            {mistakes.length > 0 && (
                <section className="practice-mistakes">
                    <button
                        type="button"
                        className="btn btn-secondary"
                        onClick={() => setShowMistakes((prev) => !prev)}
                    >
                        {showMistakes
                            ? "Hide mistakes"
                            : `Review mistakes (${mistakes.length})`}
                    </button>

                    {showMistakes && (
                        <div className="practice-mistakes__list">
                            {mistakes.map((mistake) => (
                                <div
                                    key={mistake.questionId}
                                    className="practice-mistakes__item"
                                >
                                    <h3>{mistake.questionText}</h3>

                                    <p className="practice-mistakes__incorrect">
                                        Your answer: {mistake.selectedAnswer}
                                    </p>

                                    <p className="practice-mistakes__correct">
                                        Correct answer: {mistake.correctAnswer}
                                    </p>
                                </div>
                            ))}
                        </div>
                    )}
                </section>
            )}

            <button
                type="button"
                className="btn btn-primary"
                onClick={() => navigate("/practice")}
            >
                Back to practice
            </button>
        </div>
    );
}