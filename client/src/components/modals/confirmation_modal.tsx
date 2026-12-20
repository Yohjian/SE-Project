
import type { ReactNode } from "react";
import Modal from "./modal";

type ConfirmationModalProps = {
    title: string;
    message: ReactNode;
    confirmText?: string;
    cancelText?: string;
    isDangerous?: boolean;
    isSaving?: boolean;
    onConfirm: () => void;
    onCancel: () => void;
};

export default function ConfirmationModal({
    title,
    message,
    confirmText = "Confirm",
    cancelText = "Cancel",
    isDangerous = false,
    isSaving = false,
    onConfirm,
    onCancel,
}: ConfirmationModalProps) {
    return (
        <Modal
            title={title}
            onClose={onCancel}
            closeDisabled={isSaving}
        >
            <p className="modal-text">{message}</p>

            <div className="modal-actions">
                <button
                    type="button"
                    className="btn btn-secondary"
                    onClick={onCancel}
                    disabled={isSaving}
                >
                    {cancelText}
                </button>

                <button
                    type="button"
                    className={
                        isDangerous
                            ? "btn btn-danger"
                            : "btn btn-primary"
                    }
                    onClick={onConfirm}
                    disabled={isSaving}
                >
                    {isSaving ? "Please wait..." : confirmText}
                </button>
            </div>
        </Modal>
    );
}
