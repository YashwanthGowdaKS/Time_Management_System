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
-- Table structure for table `activity_logs`
--

DROP TABLE IF EXISTS `activity_logs`;
/*!40101 SET @saved_cs_client     = @@character_set_client */;
/*!50503 SET character_set_client = utf8mb4 */;
CREATE TABLE `activity_logs` (
  `activity_id` int NOT NULL AUTO_INCREMENT,
  `user_id` int DEFAULT NULL,
  `user_name` varchar(100) DEFAULT NULL,
  `user_role` varchar(50) DEFAULT NULL,
  `activity_type` varchar(100) NOT NULL,
  `description` text,
  `created_at` datetime DEFAULT CURRENT_TIMESTAMP,
  PRIMARY KEY (`activity_id`),
  KEY `idx_activity_user` (`user_id`),
  KEY `idx_activity_created` (`created_at`)
) ENGINE=InnoDB AUTO_INCREMENT=31 DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;
/*!40101 SET character_set_client = @saved_cs_client */;

--
-- Dumping data for table `activity_logs`
--

LOCK TABLES `activity_logs` WRITE;
/*!40000 ALTER TABLE `activity_logs` DISABLE KEYS */;
INSERT INTO `activity_logs` VALUES (1,13,'Manager 1','Manager1','Task Assigned','Assigned task \'API Development\' to employee \'Hanish\' with 1 manager attachment(s).','2026-12-10 10:11:33'),(2,13,'Manager 1','Manager1','Task Assigned','Assigned task \'devops\' to employee \'Hanish\' with 0 manager attachment(s).','2026-12-10 10:13:31'),(3,6,'Hanish','Employee','Task Completed','Employee \'Hanish\' submitted task \'API Development\' with 1 attachment(s).','2026-12-10 10:15:33'),(4,6,'Hanish','Employee','Task Completed','Employee \'Hanish\' submitted task \'devops\' with 0 attachment(s).','2026-12-10 10:15:36'),(5,13,'Manager 1','Manager1','Approved','Manager approved task \'devops\' submitted by \'Hanish\'.','2026-12-10 10:16:04'),(6,13,'Manager 1','Manager1','Rejected','Manager rejected task \'API Development\' submitted by \'Hanish\'. Reason: do research on it','2026-12-10 10:16:26'),(7,6,'Hanish','Employee','Task Resubmitted','Employee \'Hanish\' submitted task \'API Development\' with 1 attachment(s).','2026-12-10 10:17:01'),(8,13,'Manager 1','Manager1','Approved','Manager approved task \'API Development\' submitted by \'Hanish\'.','2026-12-10 10:17:39'),(9,10,'System Admin','Admin','Deadline Email Settings Updated','Automatic deadline emails enabled. Reminder: 1 days, at 10:00.','2026-12-10 10:35:12'),(10,10,'System Admin','Admin','Email Sent','Admin sent \'aaaa\' to 9 recipient(s).','2026-12-10 10:36:45'),(11,10,'System Admin','Admin','Email Sent','Admin sent \'leave\' to 1 recipient(s).','2026-12-10 10:37:30'),(12,10,'System Admin','Admin','Email Sent','Admin sent \'leave\' to 1 recipient(s).','2026-12-10 10:37:55'),(13,10,'System Admin','Admin','Employee Created','Admin created employee: Somu (somu@example.com)','2026-12-10 12:01:23'),(14,10,'System Admin','Admin','Employee Updated','Admin updated employee: somu (Employee ID: 16)','2026-12-10 12:03:30'),(15,10,'System Admin','Admin','Employee Deactivated','Admin deactivated employee: somu (Employee ID: 16)','2026-12-10 12:03:47'),(16,13,'Manager 1','Manager1','Task Assigned','Assigned task \'devops\' to employee \'Hanish\' with 1 manager attachment(s).','2026-12-10 12:43:22'),(17,6,'Hanish','Employee','Task Completed','Employee \'Hanish\' submitted task \'devops\' with 0 attachment(s).','2026-12-10 12:44:01'),(18,13,'Manager 1','Manager1','Approved','Manager approved task \'devops\' submitted by \'Hanish\'.','2026-12-10 15:26:33'),(19,13,'Manager 1','Manager1','Task Assigned','Assigned task \'backend development\' to employee \'Hanish\' with 0 manager attachment(s).','2026-12-10 17:00:04'),(20,6,'Hanish','Employee','Task Completed','Employee \'Hanish\' submitted task \'backend development\' with 0 attachment(s).','2026-12-10 17:00:14'),(21,13,'Manager 1','Manager1','Approved','Manager approved task \'backend development\' submitted by \'Hanish\'.','2026-12-10 17:00:22'),(22,10,'System Admin','Admin','Deadline Email Settings Updated','Automatic deadline emails disabled. Reminder: 1 days, at 10:00.','2026-12-11 12:21:02'),(23,10,'System Admin','Admin','Deadline Email Settings Updated','Automatic deadline emails enabled. Reminder: 1 days, at 10:00.','2026-12-11 12:25:39'),(24,13,'Manager 1','Manager1','Task Assigned','Assigned task \'devops\' to employee \'Hanish\' with 0 manager attachment(s).','2026-12-11 17:02:24'),(25,6,'Hanish','Employee','Task Completed','Employee \'Hanish\' submitted task \'devops\' with 1 attachment(s).','2026-12-11 17:05:15'),(26,13,'Manager 1','Manager1','Approved','Manager approved task \'devops\' submitted by \'Hanish\'.','2026-12-11 17:05:35'),(27,10,'System Admin','Admin','Deadline Email Settings Updated','Automatic deadline emails enabled. Reminder: 1 days, at 10:00.','2026-12-14 15:29:02'),(28,13,'Manager 1','Manager1','Task Assigned','Assigned task \'update the features\' to employee \'Hanish\' with 1 manager attachment(s).','2026-12-14 15:31:18'),(29,6,'Hanish','Employee','Task Completed','Employee \'Hanish\' submitted task \'update the features\' with 1 attachment(s).','2026-12-14 15:32:58'),(30,13,'Manager 1','Manager1','Approved','Manager approved task \'update the features\' submitted by \'Hanish\'.','2026-12-14 15:33:51');
/*!40000 ALTER TABLE `activity_logs` ENABLE KEYS */;
UNLOCK TABLES;
/*!40103 SET TIME_ZONE=@OLD_TIME_ZONE */;

/*!40101 SET SQL_MODE=@OLD_SQL_MODE */;
/*!40014 SET FOREIGN_KEY_CHECKS=@OLD_FOREIGN_KEY_CHECKS */;
/*!40014 SET UNIQUE_CHECKS=@OLD_UNIQUE_CHECKS */;
/*!40101 SET CHARACTER_SET_CLIENT=@OLD_CHARACTER_SET_CLIENT */;
/*!40101 SET CHARACTER_SET_RESULTS=@OLD_CHARACTER_SET_RESULTS */;
/*!40101 SET COLLATION_CONNECTION=@OLD_COLLATION_CONNECTION */;
/*!40111 SET SQL_NOTES=@OLD_SQL_NOTES */;

-- Dump completed on 2026-12-22 14:33:56
