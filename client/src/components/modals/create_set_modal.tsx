import { useState } from "react";
import { createPortal } from "react-dom";

import type { SetFolder } from "../../api/types";
import { useNotification } from "../notification";
import { SET_NAME_MAX } from "../../utils/limits";

type CreateSetModalProps = {
    folders: SetFolder[];
    initialFolderId: number | null;
    onClose: () => void;
    /** Resolves to true when the set was created. */
    onCreate: (name: string, folderId: number) => Promise<boolean>;
};

export default function CreateSetModal({
    folders,
    initialFolderId,
    onClose,
    onCreate,
}: CreateSetModalProps) {
    const [newSetName, setNewSetName] = useState("");
    const [newSetFolderId, setNewSetFolderId] = useState(initialFolderId);
    const [isSavingSet, setIsSavingSet] = useState(false);

    const { showNotification } = useNotification();

    const handleAddSet = async () => {
        const name = newSetName.trim();

        if (!name || isSavingSet) return;

        if (newSetFolderId === null) {
            showNotification("Select a folder before creating a set.");
            return;
        }

        setIsSavingSet(true);

        try {
            if (await onCreate(name, newSetFolderId)) onClose();
        } finally {
            setIsSavingSet(false);
        }
    };

    return createPortal(
        <div
            className="folder-modal-overlay"
            onMouseDown={(event) => {
                if (event.target === event.currentTarget && !isSavingSet) {
                    onClose();
                }
            }}
        >
            <div
                className="folder-modal"
                role="dialog"
                aria-modal="true"
                aria-labelledby="create-set-title"
            >
                <h2 id="create-set-title">Create new set</h2>

                <form
                    onSubmit={(event) => {
                        event.preventDefault();
                        void handleAddSet();
                    }}
                >
                    <label htmlFor="new-set-name">Set name</label>

                    <input
                        id="new-set-name"
                        autoFocus
                        className="input"
                        type="text"
                        placeholder="Enter set name..."
                        value={newSetName}
                        onChange={(event) => setNewSetName(event.target.value)}
                        maxLength={SET_NAME_MAX}
                        disabled={isSavingSet}
                    />

                    <label htmlFor="new-set-folder">Folder</label>

                    <select
                        id="new-set-folder"
                        className="input"
                        value={newSetFolderId ?? ""}
                        onChange={(event) =>
                            setNewSetFolderId(
                                event.target.value
                                    ? Number(event.target.value)
                                    : null,
                            )
                        }
                        disabled={isSavingSet}
                    >
                        <option value="" disabled>
                            Select a folder
                        </option>

                        {folders.map((folder) => (
                            <option key={folder.id} value={folder.id}>
                                {folder.name}
                            </option>
                        ))}
                    </select>

                    <div className="folder-modal-actions">
                        <button
                            type="button"
                            className="btn btn-secondary"
                            onClick={onClose}
                            disabled={isSavingSet}
                        >
                            Cancel
                        </button>

                        <button
                            type="submit"
                            className="btn btn-primary"
                            disabled={
                                isSavingSet ||
                                !newSetName.trim() ||
                                newSetFolderId === null
                            }
                        >
                            {isSavingSet ? "Creating..." : "Create set"}
                        </button>
                    </div>
                </form>
            </div>
        </div>,
        document.body,
    );
}
