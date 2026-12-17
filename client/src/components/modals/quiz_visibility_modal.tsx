import ConfirmationModal from "./confirmation_modal";

type QuizVisibilityModalProps = {
    isPublic: boolean;
    isSaving: boolean;
    onConfirm: () => void;
    onCancel: () => void;
};

export default function QuizVisibilityModal({
    isPublic,
    isSaving,
    onConfirm,
    onCancel,
}: QuizVisibilityModalProps) {
    return (
        <ConfirmationModal
            title="Change quiz visibility?"
            message={
                isPublic
                    ? "Are you sure you want to make this quiz public?"
                    : "Are you sure you want to make this quiz private?"
            }
            isSaving={isSaving}
            onConfirm={onConfirm}
            onCancel={onCancel}
        />
    );
}