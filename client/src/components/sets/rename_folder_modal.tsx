import { useState } from "react";
import { createPortal } from "react-dom";

import type { SetFolder } from "../../api/types";
import { useNotification } from "../notification";
import { FOLDER_NAME_MAX } from "../../utils/limits";

type RenameFolderModalProps = {
    folder: SetFolder;
    onClose: () => void;
    /** Resolves to true when the folder was renamed. */
    onRename: (folder: SetFolder, name: string) => Promise<boolean>;
};

export default function RenameFolderModal({
    folder,
    onClose,
    onRename,
}: RenameFolderModalProps) {
    const [renameValue, setRenameValue] = useState(folder.name);
    const [isRenamingFolder, setIsRenamingFolder] = useState(false);

    const { showNotification } = useNotification();

    const handleRenameFolder = async () => {
        if (isRenamingFolder) return;

        const name = renameValue.trim();

        if (!name) {
            showNotification("Folder name cannot be empty.");
            return;
        }

        if (name === folder.name) {
            onClose();
            return;
        }

        setIsRenamingFolder(true);

        try {
            if (await onRename(folder, name)) onClose();
        } finally {
            setIsRenamingFolder(false);
        }
    };

    return createPortal(
        <div
            className="folder-modal-overlay"
            onMouseDown={(event) => {
                if (event.target === event.currentTarget && !isRenamingFolder) {
                    onClose();
                }
            }}
        >
            <div
                className="folder-modal"
                role="dialog"
                aria-modal="true"
                aria-labelledby="rename-folder-title"
            >
                <h2 id="rename-folder-title">Rename folder</h2>

                <form
                    onSubmit={(event) => {
                        event.preventDefault();
                        void handleRenameFolder();
                    }}
                >
                    <input
                        autoFocus
                        className="input"
                        type="text"
                        value={renameValue}
                        onChange={(event) => setRenameValue(event.target.value)}
                        placeholder="Folder name"
                        maxLength={FOLDER_NAME_MAX}
                        disabled={isRenamingFolder}
                        onKeyDown={(event) => {
                            if (event.key === "Escape" && !isRenamingFolder) {
                                onClose();
                            }
                        }}
                    />

                    <div className="folder-modal-actions">
                        <button
                            type="button"
                            className="btn btn-secondary"
                            onClick={onClose}
                            disabled={isRenamingFolder}
                        >
                            Cancel
                        </button>

                        <button
                            type="submit"
                            className="btn btn-primary"
                            disabled={isRenamingFolder || !renameValue.trim()}
                        >
                            {isRenamingFolder ? "Saving..." : "Save"}
                        </button>
                    </div>
                </form>
            </div>
        </div>,
        document.body,
    );
}
