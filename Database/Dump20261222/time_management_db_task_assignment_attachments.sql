-- MySQL dump 10.13  Distrib 8.0.46, for Win64 (x86_64)
--
-- Host: localhost    Database: time_management_db
-- ------------------------------------------------------
-- Server version	8.0.46

/*!40101 SET @OLD_CHARACTER_SET_CLIENT=@@CHARACTER_SET_CLIENT */;
/*!40101 SET @OLD_CHARACTER_SET_RESULTS=@@CHARACTER_SET_RESULTS */;
/*!40101 SET @OLD_COLLATION_CONNECTION=@@COLLATION_CONNECTION */;
/*!50503 SET NAMES utf8 */;
/*!40103 SET @OLD_TIME_ZONE=@@TIME_ZONE */;
/*!40103 SET TIME_ZONE='+00:00' */;
/*!40014 SET @OLD_UNIQUE_CHECKS=@@UNIQUE_CHECKS, UNIQUE_CHECKS=0 */;
/*!40014 SET @OLD_FOREIGN_KEY_CHECKS=@@FOREIGN_KEY_CHECKS, FOREIGN_KEY_CHECKS=0 */;
/*!40101 SET @OLD_SQL_MODE=@@SQL_MODE, SQL_MODE='NO_AUTO_VALUE_ON_ZERO' */;
/*!40111 SET @OLD_SQL_NOTES=@@SQL_NOTES, SQL_NOTES=0 */;

--
-- Table structure for table `task_assignment_attachments`
--

DROP TABLE IF EXISTS `task_assignment_attachments`;
/*!40101 SET @saved_cs_client     = @@character_set_client */;
/*!50503 SET character_set_client = utf8mb4 */;
CREATE TABLE `task_assignment_attachments` (
  `attachment_id` int NOT NULL AUTO_INCREMENT,
  `assignment_id` int NOT NULL,
  `uploaded_by` int NOT NULL,
  `original_file_name` varchar(255) NOT NULL,
  `stored_file_name` varchar(255) NOT NULL,
  `file_path` varchar(500) NOT NULL,
  `content_type` varchar(150) DEFAULT NULL,
  `file_size` bigint NOT NULL,
  `uploaded_at` datetime NOT NULL DEFAULT CURRENT_TIMESTAMP,
  PRIMARY KEY (`attachment_id`),
  KEY `idx_task_assignment_attachments_assignment_id` (`assignment_id`),
  KEY `idx_task_assignment_attachments_uploaded_by` (`uploaded_by`)
) ENGINE=InnoDB AUTO_INCREMENT=4 DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;
/*!40101 SET character_set_client = @saved_cs_client */;

--
-- Dumping data for table `task_assignment_attachments`
--

LOCK TABLES `task_assignment_attachments` WRITE;
/*!40000 ALTER TABLE `task_assignment_attachments` DISABLE KEYS */;
INSERT INTO `task_assignment_attachments` VALUES (1,1,13,'WorkTrack_Analytics_2026-12-09.pdf','Manager_13_Assignment_1_02e1c62df10943739231189edd9c4ab2.pdf','Uploads\\TaskAssignments\\ManagerAttachedFiles\\Manager_13_Assignment_1_02e1c62df10943739231189edd9c4ab2.pdf','application/pdf',219373,'2026-12-10 10:11:33'),(2,3,13,'WorkTrack_Analytics_2026-12-10 (1).pdf','Manager_13_Assignment_3_764051a5e1cc48ab90541c8dc528736d.pdf','Uploads\\TaskAssignments\\ManagerAttachedFiles\\Manager_13_Assignment_3_764051a5e1cc48ab90541c8dc528736d.pdf','application/pdf',192501,'2026-12-10 12:43:22'),(3,6,13,'WorkTrack_Analytics_2026-12-14.pdf','Manager_13_Assignment_6_4ce58f4078ea483bac554d5dd1c5c7dd.pdf','Uploads\\TaskAssignments\\ManagerAttachedFiles\\Manager_13_Assignment_6_4ce58f4078ea483bac554d5dd1c5c7dd.pdf','application/pdf',241258,'2026-12-14 15:31:18');
/*!40000 ALTER TABLE `task_assignment_attachments` ENABLE KEYS */;
UNLOCK TABLES;
/*!40103 SET TIME_ZONE=@OLD_TIME_ZONE */;

/*!40101 SET SQL_MODE=@OLD_SQL_MODE */;
/*!40014 SET FOREIGN_KEY_CHECKS=@OLD_FOREIGN_KEY_CHECKS */;
/*!40014 SET UNIQUE_CHECKS=@OLD_UNIQUE_CHECKS */;
/*!40101 SET CHARACTER_SET_CLIENT=@OLD_CHARACTER_SET_CLIENT */;
/*!40101 SET CHARACTER_SET_RESULTS=@OLD_CHARACTER_SET_RESULTS */;
/*!40101 SET COLLATION_CONNECTION=@OLD_COLLATION_CONNECTION */;
/*!40111 SET SQL_NOTES=@OLD_SQL_NOTES */;

-- Dump completed on 2026-12-22 14:33:57
