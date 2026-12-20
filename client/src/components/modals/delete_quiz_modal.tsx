import ConfirmationModal from "./confirmation_modal";

type DeleteQuizModalProps = {
    quizTitle?: string;
    onCancel: () => void;
    onConfirm: () => void;
};

export default function DeleteQuizModal({
    quizTitle,
    onCancel,
    onConfirm,
}: DeleteQuizModalProps) {
    return (
        <ConfirmationModal
            title="Delete quiz?"
            message={
                <>
                    {quizTitle ? (
                        <strong>“{quizTitle}”</strong>
                    ) : (
                        "This quiz"
                    )}{" "}
                    and all its questions will be permanently
                    deleted. This can’t be undone.
                </>
            }
            confirmText="Delete quiz"
            isDangerous
            onCancel={onCancel}
            onConfirm={onConfirm}
        />
    );
}