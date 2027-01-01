import { createBrowserRouter, Navigate } from "react-router";
import { AppShell } from "@/components/AppShell";
import { AboutPage } from "@/pages/AboutPage";
import { AdminInvitationsPage } from "@/pages/AdminInvitationsPage";
import { AdminLogPage } from "@/pages/AdminLogPage";
import { AdminSettingsPage } from "@/pages/AdminSettingsPage";
import { AdminUserCreatePage } from "@/pages/AdminUserCreatePage";
import { AdminUserDetailPage } from "@/pages/AdminUserDetailPage";
import { AdminUsersPage } from "@/pages/AdminUsersPage";
import { AiKeysPage } from "@/pages/AiKeysPage";
import { AgentProposalsPage } from "@/pages/agent/AgentProposalsPage";
import { BiblePage } from "@/pages/BiblePage";
import { BooksTransferPage } from "@/pages/BooksTransferPage";
import { BulkReplacePage } from "@/pages/BulkReplacePage";
import { ChangePasswordPage } from "@/pages/ChangePasswordPage";
import { ChapterPage } from "@/pages/ChapterPage";
import { ColorGroupPage } from "@/pages/ColorGroupPage";
import { ColorGroupsPage } from "@/pages/ColorGroupsPage";
import { ColorLayerPage } from "@/pages/ColorLayerPage";
import { ColorLayersPage } from "@/pages/ColorLayersPage";
import { DataQualityPage } from "@/pages/DataQualityPage";
import { EditBookPage } from "@/pages/EditBookPage";
import { EditLibraryPage } from "@/pages/EditLibraryPage";
import { ForgotPasswordPage, MagicLinkRequestPage } from "@/pages/EmailRequestPage";
import { GrammarPage } from "@/pages/GrammarPage";
import { LearnPage } from "@/pages/LearnPage";
import { LemmaEditorPage } from "@/pages/LemmaEditorPage";
import { LibraryBookPage } from "@/pages/LibraryBookPage";
import { LibraryPage } from "@/pages/LibraryPage";
import { LxxReviewPage } from "@/pages/LxxReviewPage";
import { MagicLinkLoginPage } from "@/pages/MagicLinkLoginPage";
import { MaintainerPage } from "@/pages/MaintainerPage";
import { MyNotesPage } from "@/pages/MyNotesPage";
import { NewBookPage } from "@/pages/NewBookPage";
import { NoteReviewPage } from "@/pages/NoteReviewPage";
import { NotFoundPage } from "@/pages/NotFoundPage";
import { PasskeysPage } from "@/pages/PasskeysPage";
import { NewPrintLayoutPage, PrintLayoutPage } from "@/pages/PrintLayoutPage";
import { PrintLayoutsPage } from "@/pages/PrintLayoutsPage";
import { PrintPagePage } from "@/pages/PrintPagePage";
import { PrintReviewPage } from "@/pages/PrintReviewPage";
import { PrivacyPage } from "@/pages/PrivacyPage";
import { ReadingPage } from "@/pages/ReadingPage";
import { RegisterPage } from "@/pages/RegisterPage";
import { ResetPasswordPage } from "@/pages/ResetPasswordPage";
import { SeedImportsPage } from "@/pages/SeedImportsPage";
import { SetupPage } from "@/pages/SetupPage";
import { SignInPage } from "@/pages/SignInPage";
import { SpeakerReviewPage } from "@/pages/SpeakerReviewPage";
import { StrongsPage } from "@/pages/StrongsPage";
import { EditStudyGoalPage, NewStudyGoalPage } from "@/pages/StudyGoalFormPage";
import { StudyGoalPage } from "@/pages/StudyGoalPage";
import { StudySessionPage } from "@/pages/StudySessionPage";
import { TskReviewPage } from "@/pages/TskReviewPage";
import { VerifyEmailPage } from "@/pages/VerifyEmailPage";
import { VocabDetailPage } from "@/pages/VocabDetailPage";
import { VocabEditorListPage } from "@/pages/VocabEditorListPage";
import { VocabEditorPage } from "@/pages/VocabEditorPage";
import { VocabListPage } from "@/pages/VocabListPage";

export const router = createBrowserRouter([
  {
    element: <AppShell />,
    children: [
      { index: true, element: <Navigate to="/bible" replace /> },
      { path: "about", element: <AboutPage /> },
      { path: "datenschutz", element: <PrivacyPage /> },
      { path: "privacy", element: <PrivacyPage /> },
      { path: "bible", element: <BiblePage /> },
      { path: "bible/strongs/:strongs", element: <StrongsPage /> },
      {
        path: "bible/:bookId/:chapter",
        element: <ChapterPage />,
        handle: { spacing: "tight", width: "full" },
      },
      { path: "vocab", element: <VocabListPage /> },
      { path: "vocab/:id", element: <VocabDetailPage /> },
      { path: "grammar/:lemmaKey?", element: <GrammarPage />, handle: { width: "full" } },
      { path: "learn", element: <LearnPage /> },
      { path: "learn/:course", element: <StudySessionPage /> },
      { path: "color-layers", element: <ColorLayersPage /> },
      { path: "color-layers/:id", element: <ColorLayerPage /> },
      { path: "color-groups", element: <ColorGroupsPage /> },
      { path: "color-groups/:id", element: <ColorGroupPage /> },
      { path: "books", element: <LibraryPage /> },
      { path: "books/new", element: <NewBookPage /> },
      { path: "books/transfer", element: <BooksTransferPage /> },
      { path: "books/:id", element: <LibraryBookPage /> },
      { path: "books/:id/edit", element: <EditBookPage /> },
      { path: "books/goals/new", element: <NewStudyGoalPage /> },
      { path: "books/goals/:id", element: <StudyGoalPage /> },
      { path: "books/goals/:id/edit", element: <EditStudyGoalPage /> },
      { path: "print-layouts", element: <PrintLayoutsPage /> },
      { path: "print-layouts/new", element: <NewPrintLayoutPage /> },
      { path: "print-layouts/:id", element: <PrintLayoutPage /> },
      { path: "edit/library", element: <EditLibraryPage /> },
      { path: "edit/print-layouts", element: <PrintReviewPage /> },
      {
        path: "edit/print-layouts/:id/:page",
        element: <PrintPagePage />,
        handle: { width: "full" },
      },
      { path: "login", element: <SignInPage /> },
      { path: "register", element: <RegisterPage /> },
      { path: "forgot-password", element: <ForgotPasswordPage /> },
      { path: "reset-password", element: <ResetPasswordPage /> },
      { path: "magic-link", element: <MagicLinkRequestPage /> },
      { path: "magic-link-login", element: <MagicLinkLoginPage /> },
      { path: "verify-email", element: <VerifyEmailPage /> },
      { path: "account/passkeys", element: <PasskeysPage /> },
      { path: "account/password", element: <ChangePasswordPage /> },
      { path: "account/ai-keys", element: <AiKeysPage /> },
      { path: "notes", element: <MyNotesPage /> },
      { path: "reading", element: <ReadingPage /> },
      { path: "edit/lemmas", element: <LemmaEditorPage />, handle: { layout: "fill" } },
      {
        path: "edit/lemmas/:bookId/:chapter",
        element: <LemmaEditorPage />,
        handle: { layout: "fill" },
      },
      { path: "edit/vocab", element: <VocabEditorListPage /> },
      { path: "edit/vocab/:id", element: <VocabEditorPage /> },
      { path: "edit/imports", element: <SeedImportsPage /> },
      { path: "edit/setup", element: <SetupPage /> },
      { path: "edit/notes", element: <NoteReviewPage /> },
      { path: "edit/tsk", element: <TskReviewPage /> },
      { path: "edit/speakers", element: <SpeakerReviewPage /> },
      {
        path: "edit/lxx/:bookId?/:chapter?",
        element: <LxxReviewPage />,
        handle: { layout: "fill" },
      },
      { path: "edit/quality", element: <DataQualityPage /> },
      { path: "edit/maintainer", element: <MaintainerPage /> },
      { path: "edit/proposals/:runId?/:proposalId?", element: <AgentProposalsPage /> },
      { path: "edit/revision/replace", element: <BulkReplacePage /> },
      { path: "admin/users", element: <AdminUsersPage /> },
      { path: "admin/users/new", element: <AdminUserCreatePage /> },
      { path: "admin/users/:id", element: <AdminUserDetailPage /> },
      { path: "admin/invitations", element: <AdminInvitationsPage /> },
      { path: "admin/log", element: <AdminLogPage /> },
      { path: "admin/settings", element: <AdminSettingsPage /> },
      { path: "*", element: <NotFoundPage /> },
    ],
  },
]);
