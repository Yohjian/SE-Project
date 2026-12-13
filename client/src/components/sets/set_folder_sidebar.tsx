import { useState } from "react";

import type { SetFolder, SetSummary } from "../../api/types";
import { FOLDER_NAME_MAX } from "../../utils/limits";

type SetFolderSidebarProps = {
    folders: SetFolder[];
    sets: SetSummary[];
    selectedFolderId: number | null;
    selectedSetId: number | null;
    expandedFolders: Set<number>;
    /** Resolves to true when the folder was created. */
    onCreateFolder: (name: string) => Promise<boolean>;
    onAddSet: () => void;
    onFolderClick: (folderId: number) => void;
    onRenameFolder: (folder: SetFolder) => void;
    onDeleteFolder: (folder: SetFolder) => void;
    onSelectSet: (set: SetSummary) => void;
    onDeleteSet: (setId: number) => void;
};

export default function SetFolderSidebar({
    folders,
    sets,
    selectedFolderId,
    selectedSetId,
    expandedFolders,
    onCreateFolder,
    onAddSet,
    onFolderClick,
    onRenameFolder,
    onDeleteFolder,
    onSelectSet,
    onDeleteSet,
}: SetFolderSidebarProps) {
    const [newFolderName, setNewFolderName] = useState("");
    const [isAddingFolder, setIsAddingFolder] = useState(false);
    const [isSavingFolder, setIsSavingFolder] = useState(false);

    const handleCreateFolder = async () => {
        const name = newFolderName.trim();

        if (!name || isSavingFolder) return;

        setIsSavingFolder(true);

        try {
            if (await onCreateFolder(name)) {
                setNewFolderName("");
                setIsAddingFolder(false);
            }
        } finally {
            setIsSavingFolder(false);
        }
    };

    const renderSet = (set: SetSummary) => (
        <li
            key={set.id}
            className={`sidebar-item ${
                selectedSetId === set.id ? "active" : ""
            }`}
        >
            <button
                type="button"
                className="sidebar-item-name"
                onClick={() => onSelectSet(set)}
                aria-current={selectedSetId === set.id ? "true" : undefined}
            >
                {set.name}
            </button>

            <button
                type="button"
                className="sidebar-item-delete"
                onClick={() => onDeleteSet(set.id)}
                title={`Delete ${set.name}`}
                aria-label={`Delete ${set.name}`}
            >
                ×
            </button>
        </li>
    );

    return (
        <aside className="sidebar sets-folder-sidebar">
            <div className="sidebar-header sets-sidebar-header">
                <h3 className="sidebar-title">Sets</h3>
            </div>

            <div className="sets-sidebar-actions">
                <button
                    type="button"
                    className="btn btn-primary btn-sm"
                    onClick={() => setIsAddingFolder((value) => !value)}
                >
                    + Add folder
                </button>

                <button
                    type="button"
                    className="btn btn-primary btn-sm"
                    onClick={() => {
                        onAddSet();
                        setIsAddingFolder(false);
                    }}
                >
                    + Add set
                </button>
            </div>

            {isAddingFolder && (
                <div className="sidebar-new-set">
                    <input
                        className="input"
                        type="text"
                        placeholder="Folder name..."
                        aria-label="New folder name"
                        value={newFolderName}
                        onChange={(event) =>
                            setNewFolderName(event.target.value)
                        }
                        maxLength={FOLDER_NAME_MAX}
                        onKeyDown={(event) => {
                            if (event.key === "Enter")
                                void handleCreateFolder();

                            if (event.key === "Escape")
                                setIsAddingFolder(false);
                        }}
                    />

                    <button
                        type="button"
                        className="btn btn-primary btn-sm"
                        onClick={handleCreateFolder}
                        disabled={isSavingFolder}
                    >
                        Add
                    </button>
                </div>
            )}

            <div className="sets-folder-scroll">
                {folders.map((folder) => {
                    const expanded = expandedFolders.has(folder.id);

                    return (
                        <div key={folder.id} className="sets-folder-group">
                            <div className="sets-folder-row">
                                <button
                                    type="button"
                                    className={`sets-folder-heading ${
                                        selectedFolderId === folder.id
                                            ? "sets-folder-heading--active"
                                            : ""
                                    }`}
                                    onClick={() => onFolderClick(folder.id)}
                                >
                                    <span
                                        className="sets-folder-label"
                                        title={folder.name}
                                    >
                                        <span className="sets-folder-arrow">
                                            {expanded ? "▾" : "▸"}
                                        </span>

                                        <span className="sets-folder-name">
                                            {folder.name}
                                        </span>
                                    </span>
                                </button>

                                <button
                                    type="button"
                                    className="sets-folder-action"
                                    title={`Rename ${folder.name}`}
                                    aria-label={`Rename ${folder.name}`}
                                    onClick={() => onRenameFolder(folder)}
                                >
                                    ✎
                                </button>

                                <button
                                    type="button"
                                    className="sets-folder-action"
                                    title={`Delete ${folder.name}`}
                                    aria-label={`Delete ${folder.name}`}
                                    onClick={() => onDeleteFolder(folder)}
                                >
                                    ×
                                </button>
                            </div>

                            {expanded && (
                                <ul className="sidebar-list sets-folder-sets">
                                    {sets
                                        .filter(
                                            (set) => set.folderId === folder.id,
                                        )
                                        .map(renderSet)}
                                </ul>
                            )}
                        </div>
                    );
                })}
            </div>
        </aside>
    );
}
