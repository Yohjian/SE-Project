import { useState, useEffect, useRef, useMemo, useCallback } from "react";

import { getErrorMessages } from "../api/auth";
import { cardApi, setApi, setFolderApi } from "../api/client";
import type { CardResponse, SetFolder, SetSummary } from "../api/types";
import { useNotification } from "../components/notification";
import CreateSetModal from "../components/modals/create_set_modal";
import RenameFolderModal from "../components/modals/rename_folder_modal";
import ConfirmationModal from "../components/modals/confirmation_modal";
import SetCardList from "../components/sets/set_card_list";
import SetFolderSidebar from "../components/sets/set_folder_sidebar";
import { downloadBlob, filenameFromHeader } from "../utils/download";

import "../styles/sets.css";
import "../styles/tree.css";

export default function Sets() {
    const [sets, setSets] = useState<SetSummary[]>([]);
    const [folders, setFolders] = useState<SetFolder[]>([]);

    const [selectedFolderId, setSelectedFolderId] = useState<number | null>(null);
    const [selectedSetId, setSelectedSetId] = useState<number | null>(null);

    const [expandedFolders, setExpandedFolders] = useState<Set<number>>(new Set());

    const [renamingFolder, setRenamingFolder] = useState<SetFolder | null>(null);

    const [folderToDelete, setFolderToDelete] = useState<SetFolder | null>(null);
    const [setToDelete, setSetToDelete] = useState<number | null>(null);
    const [isDeleting, setIsDeleting] = useState(false);

    const [isAddingSet, setIsAddingSet] = useState(false);
    const [newSetFolderId, setNewSetFolderId] = useState<number | null>(null);

    const [viewMode, setViewMode] = useState<"grid" | "list">("grid");

    const [search, setSearch] = useState("");
    const [isAdding, setIsAdding] = useState(false);
    const [cards, setCards] = useState<CardResponse[]>([]);
    const [showExportMenu, setShowExportMenu] = useState(false);
    const [showSortMenu, setShowSortMenu] = useState(false);
    const [sortBy, setSortBy] = useState("");
    const [sortAsc, setSortAsc] = useState(true);

    const exportRef = useRef<HTMLDivElement>(null);
    const sortRef = useRef<HTMLDivElement>(null);

    const { showNotification } = useNotification();

    const [pendingConfirmation, setPendingConfirmation] = useState<{
        title: string;
        message: string;
        confirmText: string;
        action: () => Promise<void>;
    } | null>(null);

    const [isConfirming, setIsConfirming] = useState(false);

    const filteredCards = useMemo(
        () =>
            cards.filter(
                (card) =>
                    card.term.toLowerCase().includes(search.toLowerCase()) ||
                    card.definition
                        .toLowerCase()
                        .includes(search.toLowerCase()),
            ),
        [cards, search],
    );

    const sortedCards = useMemo(() => {
        if (!sortBy) return filteredCards;
        const withKey = filteredCards.filter(
            (c) => c.metadata != null && sortBy in c.metadata,
        );
        return [...withKey].sort((a, b) => {
            const av = a.metadata[sortBy];
            const bv = b.metadata[sortBy];
            if (typeof av === "number" && typeof bv === "number")
                return sortAsc ? av - bv : bv - av;
            return sortAsc
                ? String(av).localeCompare(String(bv))
                : String(bv).localeCompare(String(av));
        });
    }, [filteredCards, sortBy, sortAsc]);

    const metadataKeys = useMemo(
        () => [...new Set(cards.flatMap((c) => Object.keys(c.metadata ?? {})))],
        [cards],
    );

    const selectedSet = useMemo(
        () => sets.find((set) => set.id === selectedSetId),
        [sets, selectedSetId],
    );

    useEffect(() => {
        const handler = (event: MouseEvent) => {
            if (
                exportRef.current &&
                !exportRef.current.contains(event.target as Node)
            )
                setShowExportMenu(false);
            if (
                sortRef.current &&
                !sortRef.current.contains(event.target as Node)
            )
                setShowSortMenu(false);
        };

        document.addEventListener("mousedown", handler);
        return () => document.removeEventListener("mousedown", handler);
    }, []);

    useEffect(() => {
        let active = true;

        Promise.all([setApi.getAll(), setFolderApi.getAll()])
            .then(([setResponse, folderResponse]) => {
                if (!active) return;

                setSets(setResponse.data);
                setFolders(folderResponse.data);
            })
            .catch(() => {
                if (active) showNotification("Failed to load sets or folders.");
            });

        return () => {
            active = false;
        };
    }, [showNotification]);

    useEffect(() => {
        if (selectedSetId === null) {
            setCards([]);
            return;
        }

        let active = true;
        setCards([]);

        setApi
            .getCards(selectedSetId)
            .then((res) => {
                if (active) setCards(res.data);
            })
            .catch(() => {
                if (active) showNotification("Failed to load cards.");
            });

        return () => {
            active = false;
        };
    }, [selectedSetId, showNotification]);

    const selectFolder = (folderId: number | null) => {
        setSelectedFolderId(folderId);
        setSelectedSetId(null);
        setIsAdding(false);
        setSearch("");
    };

    const toggleFolder = (folderId: number) => {
        setExpandedFolders((previous) => {
            const next = new Set(previous);

            if (next.has(folderId)) {
                next.delete(folderId);
            } else {
                next.add(folderId);
            }

            return next;
        });
    };

    const selectSet = (set: SetSummary) => {
        setSelectedSetId(set.id);
        setSelectedFolderId(set.folderId ?? null);
        setIsAdding(false);
        setSearch("");
    };

    const openCreateSet = () => {
        setNewSetFolderId(selectedFolderId ?? folders[0]?.id ?? null);
        setIsAddingSet(true);
    };

    const createFolder = async (name: string) => {
        try {
            const response = await setFolderApi.create(name);

            setFolders((previous) => [...previous, response.data]);

            setExpandedFolders((previous) => {
                const next = new Set(previous);
                next.add(response.data.id);
                return next;
            });

            selectFolder(response.data.id);

            showNotification("Folder created.", "success");
            return true;
        } catch (error) {
            showNotification(getErrorMessages(error, "Failed to create folder.")[0]);
            return false;
        }
    };

    const renameFolder = async (folder: SetFolder, name: string) => {
        try {
            const response = await setFolderApi.rename(folder.id, name);

            setFolders((previous) =>
                previous.map((item) =>
                    item.id === folder.id ? response.data : item,
                ),
            );

            showNotification("Folder renamed.", "success");
            return true;
        } catch (error) {
            showNotification(getErrorMessages(error, "Failed to rename folder.")[0]);
            return false;
        }
    };

    const handleDeleteFolder = async (folder: SetFolder) => {
        try {
            await setFolderApi.delete(folder.id);

            setFolders((previous) =>
                previous.filter((item) => item.id !== folder.id),
            );

            const deletedSetIds = new Set(
                sets
                    .filter((set) => set.folderId === folder.id)
                    .map((set) => set.id),
            );

            setSets((previous) =>
                previous.filter((set) => !deletedSetIds.has(set.id)),
            );

            setExpandedFolders((previous) => {
                const next = new Set(previous);
                next.delete(folder.id);
                return next;
            });

            if (
                selectedFolderId === folder.id ||
                (selectedSetId !== null && deletedSetIds.has(selectedSetId))
            ) {
                setSelectedFolderId(null);
                setSelectedSetId(null);
                setCards([]);
            }

            showNotification(
                "Folder and all its sets and cards deleted.",
                "success",
            );
        } catch (error) {
            showNotification(getErrorMessages(error, "Failed to delete folder.")[0]);
        }
    };

    const createSet = async (name: string, folderId: number) => {
        try {
            const response = await setApi.create(name, folderId);
            const created = response.data;

            setSets((previous) => [...previous, created]);

            setSelectedFolderId(folderId);
            setSelectedSetId(created.id);

            setExpandedFolders((previous) => {
                const next = new Set(previous);
                next.add(folderId);
                return next;
            });

            showNotification("Set created.", "success");
            return true;
        } catch (error) {
            showNotification(getErrorMessages(error, "Failed to create set.")[0]);
            return false;
        }
    };

    const handleDeleteSet = async (setId: number) => {

        try {
            await setApi.delete(setId);

            setSets((previous) => previous.filter((set) => set.id !== setId));

            if (selectedSetId === setId) {
                setSelectedSetId(null);
                setCards([]);
            }

            showNotification("Set deleted.", "success");
        } catch {
            showNotification("Failed to delete set.");
        }
    };

    const handleMoveSet = async (setId: number, folderId: number) => {
        try {
            await setApi.moveToFolder(setId, folderId);

            setSets((previous) =>
                previous.map((set) =>
                    set.id === setId ? { ...set, folderId } : set,
                ),
            );

            if (selectedSetId === setId) {
                setSelectedFolderId(folderId);
            }

            showNotification("Set moved.", "success");
        } catch (error) {
            showNotification(getErrorMessages(error, "Failed to move set.")[0]);
        }
    };

    const addCard = useCallback(
        async (
            term: string,
            definition: string,
            metadata: Record<string, unknown> | undefined,
        ) => {
            if (selectedSetId === null) {
                showNotification("No set selected.");
                return false;
            }

            try {
                const response = await cardApi.add(
                    selectedSetId,
                    term,
                    definition,
                    metadata,
                );

                setCards((previous) => [...previous, response.data]);

                setSets((previous) =>
                    previous.map((set) =>
                        set.id === selectedSetId
                            ? { ...set, cardCount: set.cardCount + 1 }
                            : set,
                    ),
                );

                showNotification("Card added.", "success");
                return true;
            } catch (error) {
                showNotification(getErrorMessages(error, "Failed to add card.")[0]);
                return false;
            }
        },
        [selectedSetId, showNotification],
    );

    const handleDeleteCard = useCallback(
        async (cardId: number) => {
            if (selectedSetId === null) return;

            try {
                await cardApi.delete(selectedSetId, cardId);

                setCards((previous) =>
                    previous.filter((card) => card.id !== cardId),
                );

                setSets((previous) =>
                    previous.map((set) =>
                        set.id === selectedSetId
                            ? {
                                  ...set,
                                  cardCount: Math.max(0, set.cardCount - 1),
                              }
                            : set,
                    ),
                );

                showNotification("Card deleted.", "success");
            } catch {
                showNotification("Failed to delete card.");
            }
        },
        [selectedSetId, showNotification],
    );

    const saveCardMetadata = useCallback(
        async (cardId: number, key: string, value: unknown) => {
            if (!selectedSetId) return false;

            try {
                await cardApi.setMetadata(selectedSetId, cardId, key, value);
                setCards((prev) =>
                    prev.map((c) =>
                        c.id === cardId
                            ? { ...c, metadata: { ...c.metadata, [key]: value } }
                            : c,
                    ),
                );
                showNotification("Metadata saved.", "success");
                return true;
            } catch (error) {
                showNotification(getErrorMessages(error, "Failed to save metadata.")[0]);
                return false;
            }
        },
        [selectedSetId, showNotification],
    );

    const handleExport = useCallback(
        async (format: "json" | "csv") => {
            if (selectedSetId === null) return;

            try {
                const response = await setApi.download(selectedSetId, format);

                const filename = filenameFromHeader(
                    response.headers["content-disposition"],
                    `set.${format}`,
                );

                downloadBlob(response.data, filename);
            } catch {
                showNotification("Failed to download set.");
            } finally {
                setShowExportMenu(false);
            }
        },
        [selectedSetId, showNotification],
    );

    const handleConfirmAction = async () => {
        if (!pendingConfirmation || isConfirming) return;

        setIsConfirming(true);

        try {
            await pendingConfirmation.action();
        } finally {
            setIsConfirming(false);
            setPendingConfirmation(null);
        }
    };

    return (
        <>

        {pendingConfirmation && (
            <ConfirmationModal
                title={pendingConfirmation.title}
                message={pendingConfirmation.message}
                confirmText={pendingConfirmation.confirmText}
                isDangerous
                isSaving={isConfirming}
                onConfirm={handleConfirmAction}
                onCancel={() => setPendingConfirmation(null)}
            />
        )}

        {folderToDelete !== null && (
            <ConfirmationModal
                title="Delete folder?"
                message={`"${folderToDelete.name}" and all its sets and cards will be permanently deleted. This cannot be undone.`}
                confirmText="Delete folder"
                isDangerous
                isSaving={isDeleting}
                onCancel={() => setFolderToDelete(null)}
                onConfirm={async () => {
                    if (isDeleting) return;

                    setIsDeleting(true);

                    try {
                        await handleDeleteFolder(folderToDelete);
                        setFolderToDelete(null);
                    } finally {
                        setIsDeleting(false);
                    }
                }}
            />
        )}

        {setToDelete !== null && (
            <ConfirmationModal
                title="Delete set?"
                message="This set and all its cards will be permanently deleted. This cannot be undone."
                confirmText="Delete set"
                isDangerous
                isSaving={isDeleting}
                onCancel={() => setSetToDelete(null)}
                onConfirm={async () => {
                    if (isDeleting) return;

                    setIsDeleting(true);

                    try {
                        await handleDeleteSet(setToDelete);
                        setSetToDelete(null);
                    } finally {
                        setIsDeleting(false);
                    }
                }}
            />
        )}
            {isAddingSet && (
                <CreateSetModal
                    folders={folders}
                    initialFolderId={newSetFolderId}
                    onClose={() => setIsAddingSet(false)}
                    onCreate={createSet}
                />
            )}

            {renamingFolder && (
                <RenameFolderModal
                    key={renamingFolder.id}
                    folder={renamingFolder}
                    onClose={() => setRenamingFolder(null)}
                    onRename={renameFolder}
                />
            )}

            <div className="sets-page">
                <SetFolderSidebar
                    folders={folders}
                    sets={sets}
                    selectedFolderId={selectedFolderId}
                    selectedSetId={selectedSetId}
                    expandedFolders={expandedFolders}
                    onCreateFolder={createFolder}
                    onAddSet={openCreateSet}
                    onFolderClick={(folderId) => {
                        selectFolder(folderId);
                        toggleFolder(folderId);
                    }}
                    onRenameFolder={setRenamingFolder}
                    onDeleteFolder={setFolderToDelete}
                    onSelectSet={selectSet}
                    onDeleteSet={setSetToDelete}
                />

                <div className="sets-content">
                    <div className="sets-toolbar">
                        <input
                            type="text"
                            className="input sets-toolbar__search"
                            placeholder="Search cards..."
                            aria-label="Search cards"
                            value={search}
                            onChange={(event) => setSearch(event.target.value)}
                            disabled={selectedSetId === null}
                        />

                        {selectedSet && (
                            <select
                                className="input sets-folder-select"
                                aria-label="Move set to folder"
                                value={selectedSet.folderId ?? ""}
                                onChange={(event) =>
                                    handleMoveSet(
                                        selectedSet.id,
                                        Number(event.target.value),
                                    )
                                }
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
                        )}

                        <button
                            type="button"
                            className="btn btn-secondary btn-sm"
                            onClick={() =>
                                setViewMode((mode) =>
                                    mode === "grid" ? "list" : "grid",
                                )
                            }
                        >
                            {viewMode === "grid" ? "List view" : "Grid view"}
                        </button>

                        {metadataKeys.length > 0 && (
                            <>
                                <div className="sets-export" ref={sortRef}>
                                    <button
                                        type="button"
                                        className="btn btn-secondary btn-sm"
                                        onClick={() =>
                                            setShowSortMenu((prev) => !prev)
                                        }
                                        aria-haspopup="menu"
                                        aria-expanded={showSortMenu}
                                    >
                                        {sortBy ? sortBy : "Sort by…"} ▾
                                    </button>
                                    {showSortMenu && (
                                        <div className="sets-export__menu">
                                            <button
                                                type="button"
                                                className="sets-export__item"
                                                onClick={() => {
                                                    setSortBy("");
                                                    setShowSortMenu(false);
                                                }}
                                            >
                                                No sort
                                            </button>
                                            {metadataKeys.map((k) => (
                                                <button
                                                    key={k}
                                                    type="button"
                                                    className="sets-export__item"
                                                    onClick={() => {
                                                        setSortBy(k);
                                                        setShowSortMenu(false);
                                                    }}
                                                >
                                                    {k}
                                                </button>
                                            ))}
                                        </div>
                                    )}
                                </div>
                                {sortBy && (
                                    <button
                                        type="button"
                                        className="btn btn-secondary btn-sm"
                                        onClick={() => setSortAsc((a) => !a)}
                                    >
                                        {sortAsc ? "↑ Asc" : "↓ Desc"}
                                    </button>
                                )}
                            </>
                        )}

                        <div className="sets-export" ref={exportRef}>
                            <button
                                type="button"
                                className="btn btn-secondary btn-sm"
                                onClick={() =>
                                    setShowExportMenu((value) => !value)
                                }
                                disabled={selectedSetId === null}
                                aria-haspopup="menu"
                                aria-expanded={showExportMenu}
                            >
                                Download ▾
                            </button>

                            {showExportMenu && (
                                <div className="sets-export__menu">
                                    <button
                                        type="button"
                                        className="sets-export__item"
                                        onClick={() => handleExport("json")}
                                    >
                                        JSON
                                    </button>

                                    <button
                                        type="button"
                                        className="sets-export__item"
                                        onClick={() => handleExport("csv")}
                                    >
                                        CSV
                                    </button>
                                </div>
                            )}
                        </div>
                    </div>

                    {selectedSetId === null ? (
                        <p className="sets-empty text-muted">
                            Select a set from a folder or create a new set.
                        </p>
                    ) : (
                        <SetCardList
                            cards={sortedCards}
                            viewMode={viewMode}
                            isAdding={isAdding}
                            onIsAddingChange={setIsAdding}
                            onAddCard={addCard}
                            onDeleteCard={handleDeleteCard}
                            onSaveMetadata={saveCardMetadata}
                        />
                    )}
                </div>
            </div>
        </>
    );
}
