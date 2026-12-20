import { useEffect, useState, type FormEvent } from "react";
import { Link } from "react-router-dom";
import { roomApi, RoomStatus, RoomVisibility, type Room } from "../api/rooms";
import { quizApi } from "../api/client";
import { getErrorMessages } from "../api/auth";
import type { QuizSummary } from "../api/types";
import ConfirmationModal from "../components/modals/confirmation_modal";

import "../styles/rooms.css";
import "../styles/game.css";

const STATUS_LABELS: Record<number, string> = {
    [RoomStatus.Waiting]: "Waiting",
    [RoomStatus.InProgress]: "In progress",
    [RoomStatus.Finished]: "Finished",
    [RoomStatus.Cancelled]: "Cancelled",
};

export default function Rooms() {
    const [rooms, setRooms] = useState<Room[]>([]);
    const [loading, setLoading] = useState(true);
    const [error, setError] = useState<string | null>(null);

    const [showCreateForm, setShowCreateForm] = useState(false);
    const [visibility, setVisibility] = useState<number>(RoomVisibility.Public);
    const [quizzes, setQuizzes] = useState<QuizSummary[]>([]);
    const [quizzesLoading, setQuizzesLoading] = useState(true);
    const [quizzesError, setQuizzesError] = useState<string | null>(null);
    const [selectedQuizId, setSelectedQuizId] = useState("");
    const [creating, setCreating] = useState(false);
    const [createError, setCreateError] = useState<string | null>(null);
    const [updatingVisibility, setUpdatingVisibility] = useState<number | null>(null);
    const [pendingConfirmation, setPendingConfirmation] = useState<{
        title: string;
        message: string;
        confirmText: string;
        action: () => Promise<void>;
    } | null>(null);
    const [isConfirming, setIsConfirming] = useState(false);

    useEffect(() => {
        roomApi
            .getMine()
            .then((res) => setRooms(res.data))
            .catch(() => setError("Failed to load your rooms."))
            .finally(() => setLoading(false));
    }, []);

    useEffect(() => {
        quizApi
            .getMine()
            .then((res) => setQuizzes(res.data))
            .catch(() => setQuizzesError("Could not load your quizzes."))
            .finally(() => setQuizzesLoading(false));
    }, []);

    const closeForm = () => {
        setShowCreateForm(false);
        setSelectedQuizId("");
        setVisibility(RoomVisibility.Public);
        setCreateError(null);
    };

    const handleCreateRoom = async (e: FormEvent) => {
        e.preventDefault();
        if (!selectedQuizId) return;

        setCreating(true);
        setCreateError(null);
        try {
            const { data } = await roomApi.create({
                quizId: Number(selectedQuizId),
                roomVisibility: visibility,
            });
            setRooms((current) => [data, ...current]);
            closeForm();
        } catch (err: unknown) {
            setCreateError(getErrorMessages(err, "Failed to create room.")[0]);
        } finally {
            setCreating(false);
        }
    };

    const handleVisibilityChange = async (
        room: Room,
        newVisibility: number
    ) => {
        if (room.visibility === newVisibility) return;

        setUpdatingVisibility(room.id);
        setError(null);

        try {
            const { data } = await roomApi.updateVisibility(
                room.joinCode,
                newVisibility
            );

            setRooms((current) =>
                current.map((r) =>
                    r.id === room.id ? data : r
                )
            );
        } catch (err: unknown) {
            setError(
                getErrorMessages(err, "Failed to update room visibility.")[0]
            );
        } finally {
            setUpdatingVisibility(null);
        }
    };

    const handleCloseRoom = async (room: Room) => {
        setError(null);

        try {
            await roomApi.cancel(room.joinCode);

            setRooms((current) =>
                current.map((r) =>
                    r.id === room.id
                        ? { ...r, status: RoomStatus.Cancelled }
                        : r,
                ),
            );
        } catch (err: unknown) {
            setError(
                getErrorMessages(err, "Failed to close the room.")[0],
            );
        }
    };

    const handleRestartRoom = async (room: Room) => {
        setError(null);

        try {
            await roomApi.restart(room.joinCode);

            setRooms((current) =>
                current.map((r) =>
                    r.id === room.id
                        ? {
                            ...r,
                            status: RoomStatus.Waiting,
                            participantCount: 0,
                        }
                        : r,
                ),
            );
        } catch (err: unknown) {
            setError(
                getErrorMessages(err, "Failed to restart the room.")[0],
            );
        }
    };

    const handleDeleteRoom = async (room: Room) => {
        setError(null);

        try {
            await roomApi.delete(room.joinCode);

            setRooms((current) =>
                current.filter((r) => r.id !== room.id),
            );
        } catch (err: unknown) {
            setError(
                getErrorMessages(err, "Failed to delete the room.")[0],
            );
        }
    };

    const noQuizzes = !quizzesLoading && !quizzesError && quizzes.length === 0;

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
        <div className="container">
            <header className="rooms-header">
                <h1 className="page-title">My rooms</h1>
                {!showCreateForm && (
                    <button
                        type="button"
                        className="btn btn-primary"
                        onClick={() => setShowCreateForm(true)}
                    >
                        Create room
                    </button>
                )}
            </header>

            {showCreateForm && (
                <form className="card rooms-form" onSubmit={handleCreateRoom}>
                    <h2>Create a room</h2>

                    {quizzesError && (
                        <div className="alert-error rooms-alert" role="alert">
                            {quizzesError}
                        </div>
                    )}

                    {noQuizzes ? (
                        <p className="text-muted">
                            You need a quiz before you can host a room.{" "}
                            <Link to="/quizzes" className="rooms-link">
                                Create one
                            </Link>
                        </p>
                    ) : (
                        <>
                            <div className="field">
                                <label htmlFor="quiz">Quiz</label>
                                <select
                                    id="quiz"
                                    className="input"
                                    value={selectedQuizId}
                                    onChange={(e) =>
                                        setSelectedQuizId(e.target.value)
                                    }
                                >
                                    <option value="">Select a quiz</option>
                                    {quizzes.map((quiz) => (
                                        <option
                                            key={quiz.id}
                                            value={quiz.id}
                                            disabled={quiz.questionCount === 0}
                                        >
                                            {quiz.title}
                                            {quiz.questionCount === 0 ? " (No questions)" : ""}
                                        </option>
                                    ))}
                                </select>
                            </div>

                            <div className="field">
                                <label htmlFor="roomVisibility">
                                    Visibility
                                </label>
                                <select
                                    id="roomVisibility"
                                    className="input"
                                    value={visibility}
                                    onChange={(e) =>
                                        setVisibility(Number(e.target.value))
                                    }
                                >
                                    <option value={RoomVisibility.Public}>
                                        Public
                                    </option>
                                    <option value={RoomVisibility.Private}>
                                        Private
                                    </option>
                                </select>
                                <span className="field-hint">
                                    Public rooms appear on the dashboard.
                                    Private rooms can only be joined with the
                                    room code.
                                </span>
                            </div>
                        </>
                    )}

                    {createError && (
                        <div className="alert-error rooms-alert" role="alert">
                            {createError}
                        </div>
                    )}

                    <div className="rooms-form__actions">
                        <button
                            type="button"
                            className="btn btn-secondary"
                            onClick={closeForm}
                            disabled={creating}
                        >
                            Cancel
                        </button>
                        <button
                            type="submit"
                            className="btn btn-primary"
                            disabled={!selectedQuizId || creating}
                        >
                            {creating ? "Creating…" : "Create room"}
                        </button>
                    </div>
                </form>
            )}

            {loading && <p className="text-muted">Loading rooms…</p>}

            {error && (
                <div className="alert-error" role="alert">
                    {error}
                </div>
            )}

            {!loading && !error && rooms.length === 0 && (
                <p className="text-muted">You have no rooms yet.</p>
            )}

            {rooms.length > 0 && (
                <ul className="room-list">
                    {rooms.map((room) => (
                        <li key={room.id} className="card">
                            <div className="room-row">
                                <div className="room-row__info">
                                    <h3 className="room-row__title">
                                        {room.quizTitle}
                                    </h3>
                                    <p className="text-muted">
                                        {STATUS_LABELS[room.status] ??
                                            "Unknown"}
                                        {" · "}
                                        {room.participantCount}{" "}
                                        {room.participantCount === 1
                                            ? "player"
                                            : "players"}
                                    </p>
                                    {room.status === RoomStatus.Waiting ? (
                                        <div className="field">
                                            <label htmlFor={`visibility-${room.id}`}>
                                                Visibility
                                            </label>
                                            <select
                                                id={`visibility-${room.id}`}
                                                className="input"
                                                value={room.visibility}
                                                disabled={updatingVisibility !== null}
                                                onChange={(e) =>
                                                    void handleVisibilityChange(
                                                        room,
                                                        Number(e.target.value)
                                                    )
                                                }
                                            >
                                                <option value={RoomVisibility.Public}>
                                                    Public
                                                </option>
                                                <option value={RoomVisibility.Private}>
                                                    Private
                                                </option>
                                            </select>
                                        </div>
                                    ) : (
                                        <p className="text-muted">
                                            {room.visibility === RoomVisibility.Public
                                                ? "Public"
                                                : "Private"}
                                        </p>
                                    )}
                                </div>
                                {(room.status === RoomStatus.Waiting ||
                                    room.status === RoomStatus.InProgress) && (
                                        <div className="room-row__actions">
                                            <Link
                                                to={`/rooms/${room.joinCode}/lobby`}
                                                className="btn btn-primary btn-sm"
                                            >
                                                Open
                                            </Link>
                                            {room.status === RoomStatus.Waiting && (
                                                <button
                                                    type="button"
                                                    className="btn btn-secondary btn-sm"
                                                    onClick={() =>
                                                        setPendingConfirmation({
                                                            title: "Close room",
                                                            message: `Are you sure you want to close the room for "${room.quizTitle}"? Players waiting in it will be removed.`,
                                                            confirmText: "Close room",
                                                            action: () => handleCloseRoom(room),
                                                        })
                                                    }
                                                >
                                                    Close room
                                                </button>
                                            )}
                                        </div>
                                    )}
                                {(room.status === RoomStatus.Finished ||
                                    room.status === RoomStatus.Cancelled) && (
                                        <div className="room-row__actions">

                                            <button
                                                type="button"
                                                className="btn btn-primary btn-sm"
                                                onClick={() =>
                                                    setPendingConfirmation({
                                                        title: "Restart room",
                                                        message: `Are you sure you want to restart the room for "${room.quizTitle}"? Previous players and results will be cleared.`, 
                                                        confirmText: "Restart",
                                                        action: () => handleRestartRoom(room),
                                                    })
                                                }
                                            >
                                                Restart
                                            </button>

                                            <button
                                                type="button"
                                                className="btn btn-secondary btn-sm"
                                                onClick={() =>
                                                    setPendingConfirmation({
                                                        title: "Delete room",
                                                        message: `Are you sure you want to permanently delete the room for "${room.quizTitle}"? This action cannot be undone.`,
                                                        confirmText: "Delete",
                                                        action: () => handleDeleteRoom(room),
                                                    })
                                                }
                                            >
                                                Delete
                                            </button>
                                        </div>
                                    )}
                                <div
                                    className="room-code"
                                    aria-label="Room code"
                                >
                                    {room.joinCode}
                                </div>
                            </div>
                        </li>
                    ))}
                </ul>
            )}

            {pendingConfirmation && (
                <ConfirmationModal
                    title={pendingConfirmation.title}
                    message={pendingConfirmation.message}
                    confirmText={pendingConfirmation.confirmText}
                    isDangerous
                    isSaving={isConfirming}
                    onConfirm={() => void handleConfirmAction()}
                    onCancel={() => {
                        if (!isConfirming) setPendingConfirmation(null);
                    }}
                />
            )}
        </div>
    );
}
