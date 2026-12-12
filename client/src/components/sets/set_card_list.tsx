import { useCallback, useEffect, useRef, useState } from "react";
import { createPortal } from "react-dom";

import type { CardResponse } from "../../api/types";
import { useNotification } from "../notification";

function parseMetaValue(raw: string): unknown {
    if (raw === "true") return true;
    if (raw === "false") return false;
    const n = Number(raw);
    if (raw.trim() !== "" && !isNaN(n)) return n;
    return raw;
}

interface MetaField {
    key: string;
    value: string;
}

type SetCardListProps = {
    cards: CardResponse[];
    viewMode: "grid" | "list";
    isAdding: boolean;
    onIsAddingChange: (isAdding: boolean) => void;
    /** Resolves to true when the card was added. */
    onAddCard: (
        term: string,
        definition: string,
        metadata: Record<string, unknown> | undefined,
    ) => Promise<boolean>;
    onDeleteCard: (cardId: number) => void;
    /** Resolves to true when the metadata was saved. */
    onSaveMetadata: (
        cardId: number,
        key: string,
        value: unknown,
    ) => Promise<boolean>;
};

export default function SetCardList({
    cards,
    viewMode,
    isAdding,
    onIsAddingChange,
    onAddCard,
    onDeleteCard,
    onSaveMetadata,
}: SetCardListProps) {
    const [newTerm, setNewTerm] = useState("");
    const [newDefinition, setNewDefinition] = useState("");
    const [newMetadata, setNewMetadata] = useState<MetaField[]>([]);
    const [isSaving, setIsSaving] = useState(false);
    const [editingMetaCardId, setEditingMetaCardId] = useState<number | null>(
        null,
    );
    const [metaKey, setMetaKey] = useState("");
    const [metaValue, setMetaValue] = useState("");

    const termRef = useRef<HTMLInputElement>(null);

    const { showNotification } = useNotification();

    useEffect(() => {
        if (isAdding) termRef.current?.focus();
    }, [isAdding]);

    const handleCancel = useCallback(() => {
        onIsAddingChange(false);
        setNewTerm("");
        setNewDefinition("");
        setNewMetadata([]);
    }, [onIsAddingChange]);

    const handleSave = useCallback(async () => {
        if (!newTerm.trim()) return showNotification("A term is needed!");

        if (!newDefinition.trim())
            return showNotification("A definition is needed!");

        const metadata = Object.fromEntries(
            newMetadata
                .filter((f) => f.key.trim())
                .map((f) => [f.key.trim(), parseMetaValue(f.value)]),
        );

        setIsSaving(true);

        try {
            const added = await onAddCard(
                newTerm,
                newDefinition,
                Object.keys(metadata).length > 0 ? metadata : undefined,
            );

            if (added) handleCancel();
        } finally {
            setIsSaving(false);
        }
    }, [
        newTerm,
        newDefinition,
        newMetadata,
        onAddCard,
        handleCancel,
        showNotification,
    ]);

    const handleSaveCardMeta = useCallback(
        async (cardId: number) => {
            if (!metaKey.trim()) return;

            const saved = await onSaveMetadata(
                cardId,
                metaKey.trim(),
                parseMetaValue(metaValue),
            );

            if (saved) {
                setMetaKey("");
                setMetaValue("");
                setEditingMetaCardId(null);
            }
        },
        [metaKey, metaValue, onSaveMetadata],
    );

    return (
        <>
            {isAdding &&
                createPortal(
                    <div className="sets-overlay" onClick={handleCancel} />,
                    document.body,
                )}

            <div
                className={`set-cards ${
                    viewMode === "grid" ? "set-cards--grid" : "set-cards--list"
                }`}
            >
                {cards.map((card) => (
                    <div
                        key={card.id}
                        className={`set-card ${
                            viewMode === "list" ? "set-card--list" : ""
                        }`}
                    >
                        <button
                            type="button"
                            className="set-card__delete"
                            onClick={() => onDeleteCard(card.id)}
                            title="Delete card"
                            aria-label={`Delete ${card.term}`}
                        >
                            ×
                        </button>

                        <strong className="set-card__term">{card.term}</strong>

                        <span className="set-card__definition">
                            {card.definition}
                        </span>

                        {Object.keys(card.metadata ?? {}).length > 0 && (
                            <div className="set-card__meta">
                                {Object.entries(card.metadata).map(([k, v]) => (
                                    <span
                                        key={k}
                                        className="set-card__meta-entry"
                                    >
                                        {k}: {String(v)}
                                    </span>
                                ))}
                            </div>
                        )}

                        {editingMetaCardId === card.id ? (
                            <div className="set-card__meta-form">
                                <input
                                    className="input"
                                    placeholder="Key"
                                    value={metaKey}
                                    onChange={(e) => setMetaKey(e.target.value)}
                                    autoFocus
                                />
                                <input
                                    className="input"
                                    placeholder="Value"
                                    value={metaValue}
                                    onChange={(e) =>
                                        setMetaValue(e.target.value)
                                    }
                                    onKeyDown={(e) => {
                                        if (e.key === "Enter")
                                            handleSaveCardMeta(card.id);
                                        if (e.key === "Escape")
                                            setEditingMetaCardId(null);
                                    }}
                                />
                                <div className="set-card__meta-form-actions">
                                    <button
                                        type="button"
                                        className="btn btn-secondary btn-sm"
                                        onClick={() =>
                                            setEditingMetaCardId(null)
                                        }
                                    >
                                        Cancel
                                    </button>
                                    <button
                                        type="button"
                                        className="btn btn-primary btn-sm"
                                        onClick={() =>
                                            handleSaveCardMeta(card.id)
                                        }
                                    >
                                        Save
                                    </button>
                                </div>
                            </div>
                        ) : (
                            <button
                                type="button"
                                className="set-card__meta-add"
                                onClick={() => {
                                    setEditingMetaCardId(card.id);
                                    setMetaKey("");
                                    setMetaValue("");
                                }}
                            >
                                + metadata
                            </button>
                        )}
                    </div>
                ))}

                {isAdding ? (
                    <div className="set-card set-card-form">
                        <input
                            ref={termRef}
                            className="input"
                            type="text"
                            placeholder="Term"
                            value={newTerm}
                            onChange={(event) => setNewTerm(event.target.value)}
                            onKeyDown={(event) => {
                                if (event.key === "Enter") void handleSave();
                                if (event.key === "Escape") handleCancel();
                            }}
                        />

                        <input
                            className="input"
                            type="text"
                            placeholder="Definition"
                            value={newDefinition}
                            onChange={(event) =>
                                setNewDefinition(event.target.value)
                            }
                            onKeyDown={(event) => {
                                if (event.key === "Enter") void handleSave();
                                if (event.key === "Escape") handleCancel();
                            }}
                        />

                        {newMetadata.map((field, i) => (
                            <div key={i} className="set-card-form__meta-row">
                                <input
                                    className="input"
                                    placeholder="Key"
                                    value={field.key}
                                    onChange={(e) =>
                                        setNewMetadata((prev) =>
                                            prev.map((f, j) =>
                                                j === i
                                                    ? { ...f, key: e.target.value }
                                                    : f,
                                            ),
                                        )
                                    }
                                />
                                <input
                                    className="input"
                                    placeholder="Value"
                                    value={field.value}
                                    onChange={(e) =>
                                        setNewMetadata((prev) =>
                                            prev.map((f, j) =>
                                                j === i
                                                    ? { ...f, value: e.target.value }
                                                    : f,
                                            ),
                                        )
                                    }
                                />
                                <button
                                    type="button"
                                    className="set-card-form__meta-remove"
                                    onClick={() =>
                                        setNewMetadata((prev) =>
                                            prev.filter((_, j) => j !== i),
                                        )
                                    }
                                >
                                    ×
                                </button>
                            </div>
                        ))}

                        <button
                            type="button"
                            className="set-card-form__meta-add"
                            onClick={() =>
                                setNewMetadata((prev) => [
                                    ...prev,
                                    { key: "", value: "" },
                                ])
                            }
                        >
                            + Add metadata field
                        </button>

                        <div className="set-card-form__actions">
                            <button
                                type="button"
                                className="btn btn-secondary btn-sm"
                                onClick={handleCancel}
                                disabled={isSaving}
                            >
                                Cancel
                            </button>

                            <button
                                type="button"
                                className="btn btn-primary btn-sm"
                                onClick={handleSave}
                                disabled={isSaving}
                            >
                                Save
                            </button>
                        </div>
                    </div>
                ) : (
                    <button
                        type="button"
                        className="set-card set-card--add"
                        onClick={() => onIsAddingChange(true)}
                    >
                        + Add card
                    </button>
                )}
            </div>
        </>
    );
}
